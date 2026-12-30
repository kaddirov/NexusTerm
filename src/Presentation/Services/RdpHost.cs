// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: RdpHost.cs
// Layer: Presentation
// Responsibility: RDP session host using RoyalApps RDP control.
// Architecture: RdpControl is created on the calling (UI/STA) thread and
//               exposed via EmbeddedControl for direct WindowsFormsHost
//               siting. This avoids cross-thread Win32 SetParent issues
//               that caused the black screen.
// =====================================================================

using System.Security;
using System.Windows.Forms;
using RoyalApps.Community.Rdp.WinForms.Controls;
using RdpConfig = RoyalApps.Community.Rdp.WinForms.Configuration;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Security;
using NexusTerm.Infrastructure.Services;
using WinForms = System.Windows.Forms;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// RDP host implementation using RoyalApps.Community.Rdp.WinForms.
/// The RdpControl is created on the UI thread (STA) and embedded
/// directly via WindowsFormsHost — no secondary STA thread required.
/// </summary>
public sealed class RdpHost : ISessionHost
{
    private RdpControl? _rdpControl;
    private int _lastWidth;
    private int _lastHeight;
    private bool _isDisposed;
    private bool _hasConnected;
    private bool _isConnected;
    private bool _isTerminated;
    private readonly object _stateLock = new();
    private System.Timers.Timer? _timeoutTimer;

    private bool _useLegacyMode;
    private bool _useDynamicResolution;
    private bool _ignoreCertErrors;
    private string _host = string.Empty;
    private int _port = 3389;
    private int _connectTimeoutSeconds = 15;
    private IReadOnlyDictionary<string, string>? _sessionOptions;
    private readonly ICrashLogger? _logger;
    private readonly NexusTerm.Domain.Models.AppSettings? _appSettings;

    /// <inheritdoc/>
    public int? ProcessId => null;

    /// <inheritdoc/>
    public bool IsNativeTerminal => false;

    /// <inheritdoc/>
    /// <remarks>
    /// Returns the RdpControl so SessionHostControl can set it as
    /// WindowsFormsHost.Child — the only correct way to site an ActiveX
    /// control in WPF without cross-thread window issues.
    /// </remarks>
    public object? EmbeddedControl => _rdpControl;

    /// <inheritdoc/>
    public event Action<string>? SessionTerminated;

#pragma warning disable CS0067
    /// <inheritdoc/>
    public event Action<string>? RemoteOsInfoDetected;
#pragma warning restore CS0067

    /// <inheritdoc/>
    public event Action<string>? DataReceived { add { } remove { } }

    /// <inheritdoc/>
    public void SendInput(string text) { /* Not applicable for RDP */ }

    /// <summary>Initializes a new instance of RdpHost.</summary>
    public RdpHost(ICrashLogger logger, NexusTerm.Domain.Models.AppSettings? appSettings = null)
    {
        _logger = logger;
        _appSettings = appSettings;
    }

    /// <summary>
    /// Creates and configures the RdpControl on the calling thread (must be STA/UI).
    /// Does NOT call Connect() — that is deferred to after WindowsFormsHost.Loaded.
    /// </summary>
    public void Start(NexusTerm.Domain.Models.Session session, string username, SecureString password, TimeSpan? timeout = null)
    {
        _logger?.LogInfo($"RdpHost.Start: {session.Host}:{session.Port} (Legacy={session.UseLegacyMode})", "RDP");
        _useLegacyMode = session.UseLegacyMode;
        _sessionOptions = session.Options;
        _host = session.Host;
        _port = session.Port;
        _connectTimeoutSeconds = Math.Max(15, (int)(timeout?.TotalSeconds ?? 15));

        // Create the RdpControl on the current (UI/STA) thread.
        // WindowsFormsHost requires its child to be on the same thread.
        System.Windows.Forms.Application.EnableVisualStyles();

        _rdpControl = new RdpControl
        {
            Dock = DockStyle.Fill,
            BackColor = System.Drawing.Color.Black
        };

        ConfigureRdpControl(session, username, password);

        _logger?.LogInfo("RdpHost.Start: RdpControl created and configured. Waiting for WindowsFormsHost siting.", "RDP");
    }

    private void ConfigureRdpControl(NexusTerm.Domain.Models.Session session, string username, SecureString password)
    {
        var config = _rdpControl!.RdpConfiguration;

        config.Server = session.Host;
        config.Port = session.Port;
        config.Credentials.Username = username;
        config.Credentials.Password = new RdpConfig.SensitiveString(password.ToNormalString());

        var rdpDefaults = _appSettings?.Rdp;

        bool GetOption(string key, bool defaultValue)
        {
            if (session.Options != null && session.Options.TryGetValue(key, out var val))
            {
                return bool.TryParse(val, out var result) ? result : defaultValue;
            }

            return defaultValue;
        }

        _useDynamicResolution = GetOption(RdpConstants.OptionDynamicResolution, rdpDefaults?.DynamicResolution ?? RdpConstants.DefaultDynamicResolution);
        _ignoreCertErrors = GetOption(RdpConstants.OptionIgnoreCertErrors, rdpDefaults?.IgnoreCertErrors ?? RdpConstants.DefaultIgnoreCertErrors);

        // Display
        if (_useDynamicResolution)
        {
            config.Display.DesktopWidth = 0;
            config.Display.DesktopHeight = 0;
            config.Display.ResizeBehavior = RdpConfig.ResizeBehavior.SmartReconnect;
        }
        else
        {
            var bounds = Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
            config.Display.DesktopWidth = bounds.Width;
            config.Display.DesktopHeight = bounds.Height;
            config.Display.ResizeBehavior = RdpConfig.ResizeBehavior.SmartSizing;
        }

        config.Display.ColorDepth = RdpConfig.ColorDepth.ColorDepth32Bpp;

        // Redirection
        config.Redirection.RedirectDrives = GetOption(RdpConstants.OptionRedirectDrives, rdpDefaults?.RedirectDrives ?? RdpConstants.DefaultRedirectDrives);
        config.Redirection.RedirectPrinters = GetOption(RdpConstants.OptionRedirectPrinters, rdpDefaults?.RedirectPrinters ?? RdpConstants.DefaultRedirectPrinters);
        config.Redirection.RedirectClipboard = GetOption(RdpConstants.OptionRedirectClipboard, rdpDefaults?.RedirectClipboard ?? RdpConstants.DefaultRedirectClipboard);

        // Certificate / Auth level via high-level API
        if (_useLegacyMode || _ignoreCertErrors)
        {
            config.Security.AuthenticationLevel = RdpConfig.AuthenticationLevel.NoAuthenticationOfServer;
            _logger?.LogInfo($"RdpHost: AuthenticationLevel = NoAuthenticationOfServer (Legacy={_useLegacyMode}, IgnoreCerts={_ignoreCertErrors})", "RDP");
        }
        else
        {
            try { config.Security.AuthenticationLevel = (RdpConfig.AuthenticationLevel)2; }
            catch (Exception ex) { _logger?.LogInfo($"Failed to set AuthLevel: {ex.Message}", "RDP"); }
        }

        // Wire up post-creation event to apply low-level ActiveX settings
        _rdpControl.RdpClientConfigured += OnRdpClientConfigured;

        _logger?.LogInfo("RdpHost: Configuration complete.", "RDP");
    }

    /// <summary>
    /// Initiates the RDP connection. Must be called AFTER the control has been
    /// sited in WindowsFormsHost (i.e., from the Loaded event handler).
    /// </summary>
    public void Connect()
    {
        if (_rdpControl == null)
        {
            _logger?.LogInfo("RdpHost.Connect: Control is null!", "RDP-Error");
            return;
        }
        if (_hasConnected)
        {
            _logger?.LogInfo("RdpHost.Connect: Already connected.", "RDP");
            return;
        }
        _hasConnected = true;

        if (_connectTimeoutSeconds > 0)
        {
            _timeoutTimer = new System.Timers.Timer(_connectTimeoutSeconds * 1000) { AutoReset = false };
            _timeoutTimer.Elapsed += (s, e) => HandleConnectionTimeout();
            _timeoutTimer.Start();
        }

        try
        {
            _logger?.LogInfo("RdpHost.Connect: Calling _rdpControl.Connect()...", "RDP");
            _rdpControl.Connect();
            _logger?.LogInfo("RdpHost.Connect: _rdpControl.Connect() returned.", "RDP");
        }
        catch (Exception ex)
        {
            _timeoutTimer?.Stop();
            _logger?.LogInfo($"RDP Connect failed: {ex.Message}", "RDP-Error");
        }
    }

    private void HandleConnectionTimeout()
    {
        DisconnectSafe($"Connection timed out after {_connectTimeoutSeconds} seconds.");
    }

    private void DisconnectSafe(string? reason = null)
    {
        lock (_stateLock)
        {
            if (_isTerminated && reason != null)
            {
                return;
            }

            _isTerminated = true;
        }

        _logger?.LogInfo($"RDP session disconnected: {_host}:{_port} (Reason={reason ?? "None"})", "RDP");

        if (_timeoutTimer != null)
        {
            try { _timeoutTimer.Stop(); _timeoutTimer.Dispose(); }
            catch { }
            _timeoutTimer = null;
        }

        if (_rdpControl != null)
        {
            try
            {
                if (_rdpControl.InvokeRequired)
                {
                    _rdpControl.Invoke((Action)PerformDisconnect);
                }
                else
                {
                    PerformDisconnect();
                }
            }
            catch { }
        }

        if (reason != null)
        {
            SessionTerminated?.Invoke(reason);
        }
    }

    private void PerformDisconnect()
    {
        try { _rdpControl?.Disconnect(); }
        catch (Exception ex) { _logger?.LogInfo($"Disconnect failed: {ex.Message}", "RDP"); }
    }

    private void OnRdpClientConfigured(object? sender, EventArgs e)
    {
        _logger?.LogInfo("OnRdpClientConfigured fired.", "RDP");

        if (_rdpControl?.RdpClient == null)
        {
            return;
        }

        // Wire disconnect event
        _rdpControl.RdpClient.OnDisconnected += (_, args) =>
        {
            _timeoutTimer?.Stop();
            try
            {
                dynamic disconnectArgs = args;
                int reason = (int)disconnectArgs.discReason;
                _logger?.LogInfo($"RDP OnDisconnected, reason={reason}", "RDP");
                if (reason >= 1)
                {
                    DisconnectSafe("The session has been disconnected.");
                }
            }
            catch
            {
                DisconnectSafe("The session has been disconnected.");
            }
        };

        // Wire connected event
        _rdpControl.RdpClient.OnConnected += async (_, __) =>
        {
            lock (_stateLock) { _isConnected = true; }
            _timeoutTimer?.Stop();
            _logger?.LogInfo("RDP OnConnected.", "RDP");

            if (_lastWidth > 0 && _lastHeight > 0)
            {
                // 1. Immediate resizing attempt
                Resize(_lastWidth, _lastHeight);

                // 2. Defer delayed attempts to ensure graphics engine is ready to scale
                try
                {
                    await System.Threading.Tasks.Task.Delay(500).ConfigureAwait(false);
                    Resize(_lastWidth, _lastHeight);

                    await System.Threading.Tasks.Task.Delay(1500).ConfigureAwait(false);
                    Resize(_lastWidth, _lastHeight);
                }
                catch { }
            }
        };

        // Apply low-level ActiveX settings
        try
        {
            dynamic rdp = _rdpControl.RdpClient;
            var rdpDefaults = _appSettings?.Rdp;

            // Keyboard combinations (e.g. AltGr/Alt+3 for #) redirection to remote session
            try { rdp.SecuredSettings.KeyboardHookMode = 1; } catch { }
            try { rdp.SecuredSettings2.KeyboardHookMode = 1; } catch { }

            // Allow resize
            try { rdp.AllowDisplaySizeConfig = true; } catch { }

            // Smart Sizing
            bool smartSizingEnabled = !_useDynamicResolution;
            if (_sessionOptions != null && _sessionOptions.TryGetValue("RdpSmartSizing", out var smartSizingStr))
            {
                if (bool.TryParse(smartSizingStr, out var smartSizingVal))
                {
                    smartSizingEnabled = smartSizingVal;
                }
            }
            else if (rdpDefaults != null)
            {
                smartSizingEnabled = rdpDefaults.SmartSizing;
            }
            try { rdp.AdvancedSettings2.SmartSizing = smartSizingEnabled; } catch { }

            // AuthenticationLevel override (belt AND suspenders)
            if (_useLegacyMode || _ignoreCertErrors)
            {
                try { rdp.AdvancedSettings9.AuthenticationLevel = 0; } catch { }
                try { rdp.AdvancedSettings2.AuthenticationLevel = 0; } catch { }
            }
            else
            {
                try { rdp.AdvancedSettings9.AuthenticationLevel = 2; } catch { }
            }

            // Native timeouts (minimum 15 s per spec)
            try
            {
                rdp.AdvancedSettings.ConnectTimeout = _connectTimeoutSeconds;
                rdp.AdvancedSettings2.overallConnectionTimeout = _connectTimeoutSeconds;
                rdp.AdvancedSettings2.singleConnectionTimeout = _connectTimeoutSeconds;
            }
            catch (Exception ex) { _logger?.LogInfo($"Timeout settings: {ex.Message}", "RDP"); }

            // NLA / CredSSP
            bool nlaEnabled = _sessionOptions != null &&
                              _sessionOptions.TryGetValue(RdpConstants.OptionEnableNla, out var nla)
                              ? (bool.TryParse(nla, out var nlaVal) ? nlaVal : (rdpDefaults?.EnableNla ?? RdpConstants.DefaultEnableNla))
                              : (rdpDefaults?.EnableNla ?? RdpConstants.DefaultEnableNla);

            if (_useLegacyMode)
            {
                rdp.AdvancedSettings2.EnableCredSspSupport = false;
                rdp.AdvancedSettings9.NegotiateSecurityLayer = false;
                rdp.AdvancedSettings9.AuthenticationLevel = 0;
            }
            else
            {
                rdp.AdvancedSettings2.EnableCredSspSupport = nlaEnabled;
                rdp.AdvancedSettings9.NegotiateSecurityLayer = true;
                rdp.AdvancedSettings9.AuthenticationLevel = _ignoreCertErrors ? 0 : 2;
            }

            // Connect to console/admin session
            bool adminModeEnabled = _sessionOptions != null &&
                                    _sessionOptions.TryGetValue(RdpConstants.OptionAdminMode, out var adminStr)
                                    ? (bool.TryParse(adminStr, out var adminVal) ? adminVal : (rdpDefaults?.AdminMode ?? RdpConstants.DefaultAdminMode))
                                    : (rdpDefaults?.AdminMode ?? RdpConstants.DefaultAdminMode);
            try { rdp.AdvancedSettings2.ConnectToServerConsole = adminModeEnabled; } catch { }
        }
        catch (Exception ex)
        {
            _logger?.LogInfo($"RDP settings warning: {ex.Message}", "RDP-Error");
        }
    }

    /// <inheritdoc/>
    /// <remarks>Not used in the EmbeddedControl path — kept for interface compliance.</remarks>
    public void Attach(IntPtr parentHandle) { /* No-op: EmbeddedControl path used instead */ }

    /// <inheritdoc/>
    public void Resize(int width, int height)
    {
        if (_rdpControl == null || _isDisposed || width <= 0 || height <= 0)
        {
            return;
        }

        _lastWidth = width;
        _lastHeight = height;

        Action resize = () =>
        {
            if (_rdpControl == null || _isDisposed)
            {
                return;
            }

            try
            {
                _rdpControl.Width = width;
                _rdpControl.Height = height;
            }
            catch { }

            if (_useDynamicResolution && !_useLegacyMode)
            {
                try
                {
                    dynamic rdp = _rdpControl.RdpClient!;
                    bool localIsConnected;
                    lock (_stateLock) { localIsConnected = _isConnected; }

                    short state = 0;
                    try { state = rdp.Connected; } catch { }

                    if (state == 1 || localIsConnected)
                    {
                        try
                        {
                            rdp.DesktopWidth = width;
                            rdp.DesktopHeight = height;
                            if (rdp.AdvancedSettings2 != null)
                            {
                                rdp.AdvancedSettings2.DesktopWidth = width;
                                rdp.AdvancedSettings2.DesktopHeight = height;
                            }
                            rdp.UpdateSessionSize();
                        }
                        catch (Exception ex) { _logger?.LogInfo($"UpdateSessionSize failed: {ex.Message}", "RDP"); }
                    }
                    else
                    {
                        try { rdp.DesktopWidth = width; rdp.DesktopHeight = height; } catch { }
                    }
                }
                catch (Exception ex) { _logger?.LogInfo($"Resize dynamic failed: {ex.Message}", "RDP-Error"); }
            }
        };

        try
        {
            if (_rdpControl == null || _isDisposed)
            {
                return;
            }

            if (_rdpControl.InvokeRequired)
            {
                _rdpControl.Invoke(resize);
            }
            else
            {
                resize();
            }
        }
        catch { }
    }

    /// <inheritdoc/>
    public void Detach() { /* No-op */ }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
        }

        _logger?.LogInfo("RdpHost.Dispose: Cleaning up...", "RDP");
        DisconnectSafe();

        if (_rdpControl != null)
        {
            try
            {
                if (_rdpControl.InvokeRequired)
                {
                    _rdpControl.Invoke(() => DisposeControl());
                }
                else
                {
                    DisposeControl();
                }
            }
            catch { }
        }
    }

    private void DisposeControl()
    {
        if (_rdpControl == null)
        {
            return;
        }

        _rdpControl.RdpClientConfigured -= OnRdpClientConfigured;
        try { _rdpControl.Dispose(); } catch { }
        _rdpControl = null;
    }
}
