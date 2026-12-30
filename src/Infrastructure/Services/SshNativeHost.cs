// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: SshNativeHost.cs
// Layer: Infrastructure
// Responsibility: Native SSH terminal using SSH.NET (no external process).
// =====================================================================

using System.Security;
using System.Text;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;
using NexusTerm.Domain.Security;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Security;
using System.Linq;

namespace NexusTerm.Infrastructure.Services;

/// <summary>
/// Pure C# SSH session host using SSH.NET. No external process, no window
/// embedding — provides a streaming terminal interface.
/// </summary>
public sealed class SshNativeHost : ISessionHost
{
    private SshClient? _client;
    private ShellStream? _shellStream;
    private bool _isDisposed;
    private bool _hostKeyRejected;
    private readonly IHostKeyVerifier? _hostKeyVerifier;
    private readonly ICrashLogger? _logger;
    private int _termWidth = 120;
    private int _termHeight = 40;
    private readonly StringBuilder _pendingOutput = new();
    private readonly AppSettings? _appSettings;
    private readonly List<ForwardedPort> _forwardedPorts = new();
    private System.Threading.Timer? _antiIdleTimer;

    // Default fallback timeout
    private TimeSpan _connectionTimeout = TimeSpan.FromSeconds(10); // Moved and initialized here

    /// <summary>
    /// Initializes a new instance of the <see cref="SshNativeHost"/> class.
    /// </summary>
    /// <param name="hostKeyVerifier">The host key verifier.</param>
    /// <param name="logger">The crash logger.</param>
    /// <param name="appSettings">The global application settings.</param>
    public SshNativeHost(IHostKeyVerifier? hostKeyVerifier = null, ICrashLogger? logger = null, AppSettings? appSettings = null) // Modified signature
    {
        _hostKeyVerifier = hostKeyVerifier;
        _logger = logger;
        _appSettings = appSettings; // Initialized

        if (_appSettings != null && _appSettings.ConnectionTimeout > 0)
        {
            _connectionTimeout = TimeSpan.FromSeconds(_appSettings.ConnectionTimeout);
        }
    }

    /// <inheritdoc/>
    public int? ProcessId => null;

    /// <inheritdoc/>
    public bool IsNativeTerminal => true;

    /// <inheritdoc/>
    public object? EmbeddedControl => null;

    /// <inheritdoc/>
    public event Action<string>? SessionTerminated;

    /// <inheritdoc/>
    public event Action<string>? RemoteOsInfoDetected;

    /// <inheritdoc/>
    private Action<string>? _dataReceived;

    /// <inheritdoc/>
    public event Action<string>? DataReceived
    {
        add
        {
            _dataReceived += value;
            // Replay any buffered output that arrived before the UI subscribed
            FlushPendingOutput();
        }
        remove { _dataReceived -= value; }
    }

    private bool IsTransientException(Exception ex, System.Threading.CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        if (ex is System.Net.Sockets.SocketException ||
            ex is TimeoutException ||
            ex is Renci.SshNet.Common.SshConnectionException ||
            ex is System.IO.IOException)
        {
            return true;
        }

        if (ex is AggregateException agg)
        {
            return agg.InnerExceptions.Any(inner => IsTransientException(inner, cancellationToken));
        }

        return false;
    }

    /// <summary>
    /// Connects to the SSH server asynchronously with a 10-second timeout.
    /// </summary>
    /// <exception cref="TimeoutException">Thrown when the server is unreachable within the timeout period.</exception>
    /// <exception cref="InvalidOperationException">Thrown when authentication fails or another SSH error occurs.</exception>
    public async Task ConnectAsync(string host, int port, string username, SecureString password, string? privateKeyPath = null, TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default, bool useLegacyAlgorithms = false)
    {
        if (timeout.HasValue)
        {
            _connectionTimeout = timeout.Value;
        }

        _hostKeyRejected = false;
        int maxAttempts = 3;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (useLegacyAlgorithms)
                {
                    // Build ConnectionInfo with legacy algorithms for old Cisco IOS / IOS-XE switches
                    AuthenticationMethod authMethod;
                    if (!string.IsNullOrWhiteSpace(privateKeyPath))
                    {
                        var privateKey = new PrivateKeyFile(privateKeyPath);
                        authMethod = new PrivateKeyAuthenticationMethod(username, privateKey);
                    }
                    else
                    {
                        authMethod = new PasswordAuthenticationMethod(username, password.ToNormalString());
                    }

                    var connectionInfo = new ConnectionInfo(host, port, username, authMethod);

                    // ── Ciphers: add CBC ciphers required for older Cisco IOS / switches ──
                    if (!connectionInfo.Encryptions.ContainsKey("aes128-cbc"))
                    {
                        connectionInfo.Encryptions.Add("aes128-cbc", new CipherInfo(128, (key, iv) => new Renci.SshNet.Security.Cryptography.Ciphers.AesCipher(key, iv, Renci.SshNet.Security.Cryptography.Ciphers.AesCipherMode.CBC, pkcs7Padding: false)));
                    }

                    if (!connectionInfo.Encryptions.ContainsKey("aes192-cbc"))
                    {
                        connectionInfo.Encryptions.Add("aes192-cbc", new CipherInfo(192, (key, iv) => new Renci.SshNet.Security.Cryptography.Ciphers.AesCipher(key, iv, Renci.SshNet.Security.Cryptography.Ciphers.AesCipherMode.CBC, pkcs7Padding: false)));
                    }

                    if (!connectionInfo.Encryptions.ContainsKey("aes256-cbc"))
                    {
                        connectionInfo.Encryptions.Add("aes256-cbc", new CipherInfo(256, (key, iv) => new Renci.SshNet.Security.Cryptography.Ciphers.AesCipher(key, iv, Renci.SshNet.Security.Cryptography.Ciphers.AesCipherMode.CBC, pkcs7Padding: false)));
                    }

                    if (!connectionInfo.Encryptions.ContainsKey("3des-cbc"))
                    {
                        connectionInfo.Encryptions.Add("3des-cbc", new CipherInfo(192, (key, iv) => new Renci.SshNet.Security.Cryptography.Ciphers.TripleDesCipher(key, iv, System.Security.Cryptography.CipherMode.CBC, pkcs7Padding: false)));
                    }

                    // ── HMAC: ensure legacy HMAC algorithms (hmac-md5, hmac-sha1-96, hmac-md5-96) are available ──
                    if (!connectionInfo.HmacAlgorithms.ContainsKey("hmac-md5"))
                    {
                        connectionInfo.HmacAlgorithms.Add("hmac-md5", new HashInfo(128, key => new System.Security.Cryptography.HMACMD5(key)));
                    }

                    if (!connectionInfo.HmacAlgorithms.ContainsKey("hmac-md5-96"))
                    {
                        connectionInfo.HmacAlgorithms.Add("hmac-md5-96", new HashInfo(96, key => new System.Security.Cryptography.HMACMD5(key)));
                    }

                    if (!connectionInfo.HmacAlgorithms.ContainsKey("hmac-sha1-96"))
                    {
                        connectionInfo.HmacAlgorithms.Add("hmac-sha1-96", new HashInfo(96, key => new System.Security.Cryptography.HMACSHA1(key)));
                    }

                    // ── Key Exchange: Allow legacy algorithms but reorder them to avoid Cisco bugs ──
                    // We put fixed groups (group14, group1) FIRST because group-exchange causes massive CPU delays (10s+) 
                    // on old Cisco switches. However, we MUST include group-exchange as a fallback for Huawei routers.
                    var preferredKex = new[]
                    {
                        "diffie-hellman-group14-sha1",
                        "diffie-hellman-group1-sha1",
                        "diffie-hellman-group-exchange-sha256",
                        "diffie-hellman-group-exchange-sha1"
                    };

                    var existingKex = new Dictionary<string, object>();
                    // Copy existing KEX factories
                    foreach (var kvp in connectionInfo.KeyExchangeAlgorithms)
                    {
                        existingKex[kvp.Key] = kvp.Value;
                    }

                    connectionInfo.KeyExchangeAlgorithms.Clear();

                    // Re-add in our preferred order
                    foreach (var kex in preferredKex)
                    {
                        if (existingKex.TryGetValue(kex, out var factory))
                        {
                            // In SSH.NET 2024+, KeyExchangeAlgorithms value is a Func/Type, so we cast via dynamic or use reflection
                            // But since we just extracted it from the dictionary, we can use reflection to add it back
                            var addMethod = connectionInfo.KeyExchangeAlgorithms.GetType().GetMethod("Add", new[] { typeof(string), factory.GetType() });
                            if (addMethod != null)
                            {
                                addMethod.Invoke(connectionInfo.KeyExchangeAlgorithms, new[] { kex, factory });
                            }
                        }
                    }

                    // Keep modern KEX algorithms as fallback for hybrid/newer devices in legacy mode
                    foreach (var kvp in existingKex)
                    {
                        if (!connectionInfo.KeyExchangeAlgorithms.ContainsKey(kvp.Key))
                        {
                            var addMethod = connectionInfo.KeyExchangeAlgorithms.GetType().GetMethod("Add", new[] { typeof(string), kvp.Value.GetType() });
                            addMethod?.Invoke(connectionInfo.KeyExchangeAlgorithms, new[] { kvp.Key, kvp.Value });
                        }
                    }

                    // Old Cisco devices can be very slow to generate DH keys, so we force a minimum of 15 seconds timeout
                    if (_connectionTimeout < TimeSpan.FromSeconds(15))
                    {
                        _connectionTimeout = TimeSpan.FromSeconds(15);
                    }

                    connectionInfo.Timeout = _connectionTimeout;
                    _client = new SshClient(connectionInfo);
                    _logger?.LogInfo($"SSH legacy mode enabled for {host}:{port} (Cisco/legacy device compatibility)", "SSH-Legacy");
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(privateKeyPath))
                    {
                        var privateKey = new PrivateKeyFile(privateKeyPath);
                        _client = new SshClient(host, port, username, privateKey);
                    }
                    else
                    {
                        _client = new SshClient(host, port, username, password.ToNormalString());
                    }
                }

                // Set connection timeout and keep-alive
                _client.ConnectionInfo.Timeout = _connectionTimeout;
                _client.KeepAliveInterval = TimeSpan.FromSeconds(15);

                // Advanced Host Key Verification (Point 12)
                _client.HostKeyReceived += (sender, e) =>
                {
                    if (_hostKeyVerifier != null)
                    {
                        e.CanTrust = _hostKeyVerifier.Verify(host, port, e.HostKeyName, e.FingerPrintSHA256, e.HostKey);
                        if (!e.CanTrust)
                        {
                            _hostKeyRejected = true;
                        }
                    }
                    else
                    {
                        // Reject by default if no verifier is available
                        e.CanTrust = false;
                        _hostKeyRejected = true;
                        _logger?.LogInfo($"SSH host key verification failed: No verifier available for {host}.", "SSH-Security");
                    }
                };

                // Capture pre-authentication banner (e.g., Cisco switch MOTD)
                _client.ConnectionInfo.AuthenticationBanner += (sender, e) =>
                {
                    if (!string.IsNullOrEmpty(e.BannerMessage))
                    {
                        lock (_pendingOutput)
                        {
                            _pendingOutput.Append(e.BannerMessage);
                        }
                    }
                };

                // Run the blocking Connect() off the UI thread with a timeout and support cancellation
                using var cts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                if (_connectionTimeout > TimeSpan.Zero)
                {
                    cts.CancelAfter(_connectionTimeout);
                }

                await Task.Run(() => _client.Connect(), cts.Token);
                break; // Connection succeeded, exit loop
            }
            catch (Exception ex) when (attempt < maxAttempts && !_hostKeyRejected && IsTransientException(ex, cancellationToken))
            {
                _client?.Dispose();
                _client = null;
                _logger?.LogInfo($"SSH connection attempt {attempt} failed with transient error: {ex.Message}. Retrying in 1s...", "SSH");
                await Task.Delay(1000, cancellationToken);
            }
            catch (Exception ex)
            {
                _client?.Dispose();
                _client = null;

                _logger?.LogInfo($"SSH connection to {host}:{port} failed ATTEMPT {attempt}: {ex.GetType().Name} - {ex.Message}\nStack: {ex.StackTrace}", "SSH-Error");

                if (ex is OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException("Connection cancelled by the user.");
                    }
                    throw new TimeoutException($"Connection to {host}:{port} timed out after {_connectionTimeout.TotalSeconds}s. Verify the host is reachable.");
                }
                else if (ex is TimeoutException || ex is SshOperationTimeoutException)
                {
                    throw new TimeoutException($"Connection to {host}:{port} timed out after {_connectionTimeout.TotalSeconds}s. Verify the host is reachable.", ex);
                }
                else if (ex is Renci.SshNet.Common.SshAuthenticationException authEx)
                {
                    throw new InvalidOperationException($"Authentication failed for {username}@{host}:{port}. Check your credentials.", authEx);
                }
                else if (ex is System.Net.Sockets.SocketException socketEx)
                {
                    throw new InvalidOperationException($"Unable to reach {host}:{port}. Verify the address and that the server is running.\n\nDetails: {ex.Message}", socketEx);
                }
                else
                {
                    throw new InvalidOperationException($"SSH connection to {host}:{port} failed.\n\nDetails: {ex.Message}", ex);
                }
            }

        }

        _logger?.LogInfo($"SSH connected: {username}@{host}:{port}", "SSH");

        // Start background OS / Network device detection using an independent SSH command channel
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1000);
                if (_client == null || !_client.IsConnected)
                {
                    return;
                }

                using var cmd = _client.CreateCommand("uname -s 2>/dev/null; [ -f /etc/os-release ] && cat /etc/os-release 2>/dev/null; echo \"---KERNEL---\"; uname -r 2>/dev/null; echo \"---HOSTNAME---\"; hostname 2>/dev/null; echo \"---USER---\"; whoami 2>/dev/null");
                cmd.CommandTimeout = TimeSpan.FromSeconds(3);
                string probeResult = cmd.Execute();

                if (!string.IsNullOrWhiteSpace(probeResult))
                {
                    var detection = NexusTerm.Application.Services.NetworkDeviceDetector.AnalyzeResponses(
                        probeResult, null, null, null, null, ServerVersion);
                    if (detection != null && detection.Family != NexusTerm.Domain.Models.OsFamily.Unknown)
                    {
                        _remoteOsInfo = detection.ToDelimitedString();
                        RemoteOsInfoDetected?.Invoke(_remoteOsInfo);
                        return;
                    }
                }

                // If detection failed, only set fallback if we haven't already detected a network device or OS
                if (string.IsNullOrEmpty(_remoteOsInfo) || _remoteOsInfo.StartsWith("Inconnu|") || _remoteOsInfo.StartsWith("Système distant|"))
                {
                    var fallbackResult = new NexusTerm.Domain.Models.RemoteDeviceDetectionResult
                    {
                        Name = "Inconnu",
                        Family = NexusTerm.Domain.Models.OsFamily.Unknown
                    };
                    _remoteOsInfo = fallbackResult.ToDelimitedString();
                }
            }
            catch
            {
                if (string.IsNullOrEmpty(_remoteOsInfo) || _remoteOsInfo.StartsWith("Inconnu|") || _remoteOsInfo.StartsWith("Système distant|"))
                {
                    var fallbackResult = new NexusTerm.Domain.Models.RemoteDeviceDetectionResult
                    {
                        Name = "Inconnu",
                        Family = NexusTerm.Domain.Models.OsFamily.Unknown
                    };
                    _remoteOsInfo = fallbackResult.ToDelimitedString();
                }
            }
        });

        if (_client == null)
        {
            throw new InvalidOperationException("SSH client is not connected.");
        }

        // Create interactive shell stream (like a terminal)
        _shellStream = _client.CreateShellStream(
            terminalName: "xterm-256color",
            columns: (uint)_termWidth,
            rows: (uint)_termHeight,
            width: 800,
            height: 600,
            bufferSize: 65536);

        // Read data asynchronously — OnShellDataReceived buffers data 
        // until the UI subscribes via the DataReceived event accessor
        _shellStream.DataReceived += OnShellDataReceived;

        // Start terminal-level anti-idle heartbeat to reset idle timers on Cisco/network devices
        StartAntiIdleTimer();

        _client.ErrorOccurred += (s, e) =>
        {
            System.Diagnostics.Debug.WriteLine($"SSH Error: {e.Exception.Message}");
            _logger?.LogInfo($"SSH Error: {e.Exception.Message}", "SSH-Error");
            SessionTerminated?.Invoke($"SSH Error: {e.Exception.Message}");
        };
    }

    /// <inheritdoc/>
    public void SendInput(string text)
    {
        if (_shellStream != null && _shellStream.CanWrite)
        {
            _shellStream.Write(text);
            _shellStream.Flush();
        }
    }

    private string _remoteOsInfo = string.Empty;

    /// <summary>
    /// Gets the detected operating system information of the remote host.
    /// </summary>
    public string RemoteOsInfo => _remoteOsInfo;

    /// <summary>
    /// Gets the raw server version string sent during connection handshake.
    /// </summary>
    public string ServerVersion => _client?.ConnectionInfo?.ServerVersion ?? string.Empty;

    /// <inheritdoc/>
    public void Resize(int width, int height)
    {
        // For compatibility with callers that don't compute columns.
        int cols = Math.Max(10, width / 8);
        int rows = Math.Max(5, height / 16);
        ResizeTerminal(cols, rows, width, height);
    }

    /// <inheritdoc/>
    public void ResizeTerminal(int columns, int rows, int width, int height)
    {
        _termWidth = columns;
        _termHeight = rows;

        // Send SSH channel window-change request
        if (_shellStream != null && _shellStream.CanWrite)
        {
            try
            {
                _shellStream.ChangeWindowSize((uint)columns, (uint)rows, (uint)width, (uint)height);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to resize SSH terminal: {ex.Message}");
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Embedded window methods — no-ops for native terminals
    // ─────────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public void Attach(IntPtr parentHandle) { /* No-op: native terminal */ }

    /// <inheritdoc/>
    public void Detach() { /* No-op: native terminal */ }

    // ─────────────────────────────────────────────────────────────────
    // Private
    // ─────────────────────────────────────────────────────────────────

    private void OnShellDataReceived(object? sender, Renci.SshNet.Common.ShellDataEventArgs e)
    {
        string text = Encoding.UTF8.GetString(e.Data);
        if (_dataReceived != null)
        {
            _dataReceived.Invoke(text);
        }
        else
        {
            // Buffer data that arrives before the UI subscribes
            lock (_pendingOutput)
            {
                _pendingOutput.Append(text);
            }
        }
    }

    private void FlushPendingOutput()
    {
        // Only flush if there is a subscriber to receive the data
        if (_dataReceived == null)
        {
            return;
        }

        string? buffered = null;
        lock (_pendingOutput)
        {
            if (_pendingOutput.Length > 0)
            {
                buffered = _pendingOutput.ToString();
                _pendingOutput.Clear();
            }
        }
        if (buffered != null)
        {
            _dataReceived.Invoke(buffered);
        }
    }

    /// <summary>
    /// Starts configured SSH port-forwarding tunnels on the active SSH connection.
    /// </summary>
    public void StartTunnels(IEnumerable<SshTunnelConfig> tunnels)
    {
        if (_client == null || !_client.IsConnected)
        {
            throw new InvalidOperationException("SSH client must be connected before starting tunnels.");
        }

        foreach (var config in tunnels)
        {
            if (!config.IsEnabled)
            {
                continue;
            }

            config.Validate();

            ForwardedPort port = config.Type switch
            {
                SshTunnelType.Local => new ForwardedPortLocal(
                    config.BindAddress, (uint)config.LocalPort, config.RemoteHost, (uint)config.RemotePort),
                SshTunnelType.Remote => new ForwardedPortRemote(
                    config.BindAddress, (uint)config.LocalPort, config.RemoteHost, (uint)config.RemotePort),
                SshTunnelType.DynamicSocks => new ForwardedPortDynamic(
                    config.BindAddress, (uint)config.LocalPort),
                _ => throw new ArgumentOutOfRangeException(nameof(tunnels), $"Unsupported tunnel type: {config.Type}")
            };

            _client.AddForwardedPort(port);
            port.Start();
            _forwardedPorts.Add(port);
        }
    }

    private void StopTunnels()
    {
        foreach (var port in _forwardedPorts)
        {
            try
            {
                if (port.IsStarted)
                {
                    port.Stop();
                }

                port.Dispose();
            }
            catch
            {
                // Ignore cleanup errors on dispose
            }
        }
        _forwardedPorts.Clear();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        StopAntiIdleTimer();
        StopTunnels();

        if (_shellStream != null)
        {
            _shellStream.DataReceived -= OnShellDataReceived;
            _shellStream.Close();
            _shellStream.Dispose();
        }

        if (_client != null)
        {
            var clientToDispose = _client;
            string hostInfo = $"{clientToDispose.ConnectionInfo.Username}@{clientToDispose.ConnectionInfo.Host}:{clientToDispose.ConnectionInfo.Port}";

            // Offload disconnect to background thread to avoid freezing UI
            Task.Run(() =>
            {
                try
                {
                    if (clientToDispose.IsConnected)
                    {
                        clientToDispose.Disconnect();
                    }
                }
                catch { /* Ignore disconnect errors */ }
                finally
                {
                    clientToDispose.Dispose();
                    _logger?.LogInfo($"SSH session disconnected: {hostInfo}", "SSH");
                }
            });

            _client = null;
        }

        SessionTerminated?.Invoke("The session has been disconnected.");
    }

    private void StartAntiIdleTimer()
    {
        StopAntiIdleTimer();

        if (_appSettings?.Ssh == null || !_appSettings.Ssh.EnableAntiIdle)
        {
            return;
        }

        int intervalSeconds = _appSettings.Ssh.AntiIdleIntervalSeconds > 0
            ? _appSettings.Ssh.AntiIdleIntervalSeconds
            : 60;

        _antiIdleTimer = new System.Threading.Timer(_ =>
        {
            try
            {
                if (_client != null && _client.IsConnected && _shellStream != null && _shellStream.CanWrite)
                {
                    // Send an out-of-band SSH channel window-change request (re-affirming current dimensions).
                    // This generates authentic SSH channel traffic that resets the server-side session idle timers
                    // WITHOUT writing any characters to the terminal screen (100% invisible, 0 artifacts).
                    _shellStream.ChangeWindowSize((uint)_termWidth, (uint)_termHeight, 800, 600);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Anti-Idle ping failed: {ex.Message}");
            }
        }, null, TimeSpan.FromSeconds(intervalSeconds), TimeSpan.FromSeconds(intervalSeconds));
    }

    private void StopAntiIdleTimer()
    {
        _antiIdleTimer?.Dispose();
        _antiIdleTimer = null;
    }

    /// <inheritdoc/>
    public async Task<string?> ExecuteBackgroundCommandAsync(string command, System.Threading.CancellationToken cancellationToken = default)
    {
        if (_client == null || !_client.IsConnected)
        {
            return null;
        }

        try
        {
            return await Task.Run(() =>
            {
                if (_client == null || !_client.IsConnected)
                {
                    return null;
                }

                using var sshCmd = _client.CreateCommand(command);
                sshCmd.CommandTimeout = TimeSpan.FromSeconds(3);
                var result = sshCmd.Execute();
                return sshCmd.ExitStatus == 0 ? result : null;
            }, cancellationToken);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ExecuteBackgroundCommandAsync error: {ex.Message}");
            return null;
        }
    }
}

