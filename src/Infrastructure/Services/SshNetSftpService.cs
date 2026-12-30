using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Security;

namespace NexusTerm.Infrastructure.Services;

/// <inheritdoc />
public sealed class SshNetSftpService : ISftpService
{
    private SftpClient? _client;
    private SecureString? _connectionPassword;
    private readonly IHostKeyVerifier? _hostKeyVerifier;

    private string? _host;
    private int _port;
    private string? _username;
    private string? _privateKeyPath;
    private TimeSpan? _timeout;

    /// <summary>
    /// Initializes a new instance of the <see cref="SshNetSftpService"/> class.
    /// </summary>
    /// <param name="hostKeyVerifier">The host key verifier.</param>
    public SshNetSftpService(IHostKeyVerifier? hostKeyVerifier = null)
    {
        _hostKeyVerifier = hostKeyVerifier;
    }

    /// <inheritdoc />
    public bool IsConnected => _client?.IsConnected ?? false;

    /// <inheritdoc />
    public string CurrentDirectory => _client?.WorkingDirectory ?? "/";

    /// <inheritdoc />
    public SecureString? ConnectionPassword => _connectionPassword;

    /// <inheritdoc />
    public string? ConnectionDisplayName => _client?.ConnectionInfo is { } info ? $"{info.Username}@{info.Host}" : null;

    private readonly System.Threading.SemaphoreSlim _connectLock = new(1, 1);
    private readonly System.Threading.SemaphoreSlim _sftpOpLock = new(1, 1);

    private async Task<T> RunWithSftpLockAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
    {
        await _sftpOpLock.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(action, cancellationToken);
        }
        finally
        {
            _sftpOpLock.Release();
        }
    }

    private async Task RunWithSftpLockAsync(Action action, CancellationToken cancellationToken = default)
    {
        await _sftpOpLock.WaitAsync(cancellationToken);
        try
        {
            await Task.Run(action, cancellationToken);
        }
        finally
        {
            _sftpOpLock.Release();
        }
    }

    private async Task EnsureConnectedAsync(System.Threading.CancellationToken cancellationToken = default)
    {
        if (_client != null && _client.IsConnected)
        {
            return;
        }

        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (_client != null && _client.IsConnected)
            {
                return;
            }

            bool hasKeyAuth = !string.IsNullOrWhiteSpace(_privateKeyPath);
            if (string.IsNullOrEmpty(_host) || string.IsNullOrEmpty(_username) || (_connectionPassword == null && !hasKeyAuth))
            {
                return;
            }

            await ConnectInternalAsync(_host, _port, _username, _connectionPassword, _privateKeyPath, _timeout, cancellationToken);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task ConnectAsync(string host, int port, string username, SecureString password, string? privateKeyPath = null, TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default)
    {
        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            await ConnectInternalAsync(host, port, username, password, privateKeyPath, timeout, cancellationToken);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private async Task ConnectInternalAsync(string host, int port, string username, SecureString? password, string? privateKeyPath = null, TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default)
    {
        _host = host;
        _port = port;
        _username = username;
        _privateKeyPath = privateKeyPath;
        _timeout = timeout;

        var connectionTimeout = timeout ?? TimeSpan.FromSeconds(10);
        if (!ReferenceEquals(password, _connectionPassword))
        {
            var newPassword = (string.IsNullOrWhiteSpace(privateKeyPath) && password != null)
                ? password.Copy()
                : null;
            newPassword?.MakeReadOnly();
            _connectionPassword?.Dispose();
            _connectionPassword = newPassword;
        }

        cancellationToken.ThrowIfCancellationRequested();

        using var cts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (connectionTimeout > TimeSpan.Zero)
        {
            cts.CancelAfter(connectionTimeout);
        }

        await Task.Run(() =>
        {
            ConnectionInfo connectionInfo;

            if (!string.IsNullOrWhiteSpace(privateKeyPath))
            {
                var privateKey = new PrivateKeyFile(privateKeyPath);
                connectionInfo = new ConnectionInfo(host, port, username,
                    new PrivateKeyAuthenticationMethod(username, privateKey));
            }
            else
            {
                connectionInfo = new ConnectionInfo(host, port, username,
                    new PasswordAuthenticationMethod(username, password?.ToNormalString() ?? string.Empty));
            }

            connectionInfo.Timeout = connectionTimeout;

            _client?.Dispose();
            _client = new SftpClient(connectionInfo);
            _client.OperationTimeout = TimeSpan.FromSeconds(30);
            _client.KeepAliveInterval = TimeSpan.FromSeconds(15);
            // Increase SFTP transfer buffer from 32KB to 128KB for significantly higher transfer speeds
            _client.BufferSize = 1024 * 128;

            // Advanced Host Key Verification (Point 12)
            _client.HostKeyReceived += (sender, e) =>
            {
                if (_hostKeyVerifier != null)
                {
                    e.CanTrust = _hostKeyVerifier.Verify(host, port, e.HostKeyName, e.FingerPrintSHA256, e.HostKey);
                }
                else
                {
                    e.CanTrust = false;
                }
            };

            cts.Token.ThrowIfCancellationRequested();
            try
            {
                _client.Connect();
            }
            catch
            {
                _client?.Dispose();
                _client = null;
                throw;
            }
        }, cts.Token);
    }

    /// <inheritdoc />
    public void Disconnect()
    {
        if (_client != null && _client.IsConnected)
        {
            _client.Disconnect();
        }
    }

    private async Task<SftpClient> GetConnectedClientAsync(CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        if (_client == null || !_client.IsConnected)
        {
            throw new InvalidOperationException("SFTP client is not connected.");
        }

        return _client;
    }

    /// <inheritdoc />
    public async Task<List<RemoteFileDto>> ListDirectoryAsync(string path)
    {
        var client = await GetConnectedClientAsync();

        return await RunWithSftpLockAsync(() =>
        {
            var files = client.ListDirectory(path);
            var result = new List<RemoteFileDto>();

            foreach (var file in files)
            {
                // Skip current directory link
                if (file.Name == ".")
                {
                    continue;
                }

                result.Add(new RemoteFileDto
                {
                    Name = file.Name,
                    FullPath = file.FullName,
                    IsDirectory = file.IsDirectory,
                    Length = file.Length,
                    LastWriteTime = file.LastWriteTime
                });
            }

            // Order logic: Directories first (".." at the top), then alphabetical
            return result
                .OrderByDescending(f => f.Name == "..")
                .ThenByDescending(f => f.IsDirectory)
                .ThenBy(f => f.Name)
                .ToList();
        });
    }

    /// <inheritdoc />
    public async Task ChangeDirectoryAsync(string path)
    {
        var client = await GetConnectedClientAsync();

        await RunWithSftpLockAsync(() =>
        {
            client.ChangeDirectory(path);
        });
    }

    /// <inheritdoc />
    public async Task DownloadFileAsync(string remotePath, string localPath, Action<ulong>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default, long resumeOffset = 0)
    {
        var client = await GetConnectedClientAsync(cancellationToken);

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (resumeOffset > 0)
            {
                if (!File.Exists(localPath))
                {
                    throw new InvalidOperationException($"Cannot resume download: local file '{localPath}' does not exist.");
                }

                long localLength = new FileInfo(localPath).Length;
                if (localLength < resumeOffset)
                {
                    throw new InvalidOperationException($"Cannot resume download: local file size ({localLength}) is smaller than resume offset ({resumeOffset}).");
                }

                using var remoteStream = client.OpenRead(remotePath);
                remoteStream.Seek(resumeOffset, SeekOrigin.Begin);
                using var localStream = new FileStream(localPath, FileMode.Open, FileAccess.Write, FileShare.None);
                localStream.Seek(resumeOffset, SeekOrigin.Begin);
                CopyWithProgress(remoteStream, localStream, resumeOffset, progressCallback, cancellationToken);
                localStream.SetLength(localStream.Position);
                return;
            }

            using var fileStream = File.Create(localPath);
            client.DownloadFile(remotePath, fileStream, (transferred) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                progressCallback?.Invoke(transferred);
            });
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task UploadFileAsync(string localPath, string remotePath, Action<ulong>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default, long resumeOffset = 0)
    {
        var client = await GetConnectedClientAsync(cancellationToken);

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (resumeOffset > 0)
            {
                long localLength = new FileInfo(localPath).Length;
                if (localLength < resumeOffset)
                {
                    throw new InvalidOperationException($"Cannot resume upload: local file size ({localLength}) is smaller than resume offset ({resumeOffset}).");
                }

                long remoteLength = client.GetAttributes(remotePath).Size;
                if (remoteLength < resumeOffset)
                {
                    throw new InvalidOperationException($"Cannot resume upload: remote file size ({remoteLength}) is smaller than resume offset ({resumeOffset}).");
                }

                using var localStream = File.OpenRead(localPath);
                localStream.Seek(resumeOffset, SeekOrigin.Begin);
                using var remoteStream = client.Open(remotePath, FileMode.OpenOrCreate, FileAccess.Write);
                remoteStream.Seek(resumeOffset, SeekOrigin.Begin);
                CopyWithProgress(localStream, remoteStream, resumeOffset, progressCallback, cancellationToken);
                return;
            }

            using var fileStream = File.OpenRead(localPath);
            client.UploadFile(fileStream, remotePath, (transferred) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                progressCallback?.Invoke(transferred);
            });
        }, cancellationToken);
    }

    private static void CopyWithProgress(Stream source, Stream destination, long initialOffset, Action<ulong>? progressCallback, System.Threading.CancellationToken cancellationToken)
    {
        var buffer = new byte[1024 * 128];
        long totalTransferred = initialOffset;
        int bytesRead;
        while ((bytesRead = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Write(buffer, 0, bytesRead);
            totalTransferred += bytesRead;
            progressCallback?.Invoke((ulong)totalTransferred);
        }
    }

    /// <inheritdoc />
    public async Task UploadDirectoryAsync(string localPath, string remotePath)
    {
        var client = await GetConnectedClientAsync();

        await Task.Run(() => UploadDirectoryRecursive(client, localPath, remotePath));
    }

    private static void UploadDirectoryRecursive(SftpClient client, string localPath, string remotePath)
    {
        if (!client.Exists(remotePath))
        {
            client.CreateDirectory(remotePath);
        }

        foreach (string file in Directory.GetFiles(localPath))
        {
            string fileName = Path.GetFileName(file);
            string remoteFilePath = remotePath.EndsWith(Path.AltDirectorySeparatorChar) ? remotePath + fileName : remotePath + Path.AltDirectorySeparatorChar + fileName;
            using var fileStream = File.OpenRead(file);
            client.UploadFile(fileStream, remoteFilePath);
        }

        foreach (string dir in Directory.GetDirectories(localPath))
        {
            string dirName = Path.GetFileName(dir);
            string remoteSubPath = remotePath.EndsWith(Path.AltDirectorySeparatorChar) ? remotePath + dirName : remotePath + Path.AltDirectorySeparatorChar + dirName;
            UploadDirectoryRecursive(client, dir, remoteSubPath);
        }
    }

    /// <inheritdoc />
    public async Task DeleteFileAsync(string remotePath)
    {
        var client = await GetConnectedClientAsync();

        await RunWithSftpLockAsync(() =>
        {
            client.DeleteFile(remotePath);
        });
    }

    private static string EscapeShellArg(string value) => value.Replace("'", "'\\''");

    private void WithSshClient(Action<SshClient> action)
    {
        if (_client == null || !_client.IsConnected)
        {
            throw new InvalidOperationException("SFTP client is not connected.");
        }

        using var sshClient = new SshClient(_client.ConnectionInfo);
        sshClient.KeepAliveInterval = TimeSpan.FromSeconds(15);
        sshClient.HostKeyReceived += (sender, e) =>
        {
            if (_hostKeyVerifier != null)
            {
                e.CanTrust = _hostKeyVerifier.Verify(
                    _host ?? _client.ConnectionInfo.Host,
                    _port > 0 ? _port : _client.ConnectionInfo.Port,
                    e.HostKeyName,
                    e.FingerPrintSHA256,
                    e.HostKey);
            }
            else
            {
                e.CanTrust = false;
            }
        };
        sshClient.Connect();
        try
        {
            action(sshClient);
        }
        finally
        {
            try { sshClient.Disconnect(); } catch { }
        }
    }

    private static void RunSudoCommand(SshClient sshClient, string commandText, string sudoPassword)
    {
        using var cmd = sshClient.CreateCommand($"sudo -S -p '' {commandText}");
        cmd.CommandTimeout = TimeSpan.FromSeconds(60);
        using (var inStream = cmd.CreateInputStream())
        {
            byte[] passwordBytes = System.Text.Encoding.UTF8.GetBytes(sudoPassword + "\n");
            try
            {
                inStream.Write(passwordBytes, 0, passwordBytes.Length);
                inStream.Flush();
            }
            finally
            {
                Array.Clear(passwordBytes, 0, passwordBytes.Length);
            }
        }

        var result = cmd.Execute();

        if (cmd.ExitStatus != 0)
        {
            string combinedError = ((cmd.Error ?? string.Empty) + "\n" + (result ?? string.Empty)).Trim();
            bool isPasswordError =
                combinedError.Contains("incorrect password", StringComparison.OrdinalIgnoreCase) ||
                combinedError.Contains("sorry, try again", StringComparison.OrdinalIgnoreCase) ||
                combinedError.Contains("authentication failure", StringComparison.OrdinalIgnoreCase);

            string errorMsg = isPasswordError
                ? "Mot de passe sudo incorrect."
                : $"Échec de l'élévation sudo (code {cmd.ExitStatus}):\n{combinedError}";

            throw new UnauthorizedAccessException(errorMsg);
        }
    }

    /// <inheritdoc />
    public async Task CreateEmptyFileAsync(string remotePath, string? sudoPassword = null)
    {
        var client = await GetConnectedClientAsync();

        if (string.IsNullOrEmpty(sudoPassword))
        {
            // Direct SFTP create — works when the user owns the target directory
            await RunWithSftpLockAsync(() =>
            {
                using var fileStream = client.Create(remotePath);
            });
            return;
        }

        await Task.Run(() =>
        {
            WithSshClient(sshClient =>
            {
                string safePath = EscapeShellArg(remotePath);
                RunSudoCommand(sshClient, $"touch '{safePath}'", sudoPassword);
            });
        });
    }

    /// <inheritdoc />
    public async Task<string> ReadTextFileAsync(string remotePath)
    {
        var client = await GetConnectedClientAsync();

        return await RunWithSftpLockAsync(() =>
        {
            var attrs = client.GetAttributes(remotePath);
            ValidateTextFileSize(attrs.Size, MaxEditableTextFileBytes);

            using var stream = new MemoryStream();
            client.DownloadFile(remotePath, stream);
            stream.Position = 0;
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return reader.ReadToEnd();
        });
    }

    /// <inheritdoc />
    public async Task<RemoteTextDocument> ReadTextDocumentAsync(string remotePath, CancellationToken cancellationToken = default)
    {
        var client = await GetConnectedClientAsync(cancellationToken);

        return await RunWithSftpLockAsync(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var attrs = client.GetAttributes(remotePath);
                ValidateTextFileSize(attrs.Size, MaxEditableTextFileBytes);

                using var stream = new MemoryStream();
                client.DownloadFile(remotePath, stream);
                cancellationToken.ThrowIfCancellationRequested();

                return RemoteTextDocument.Decode(stream.ToArray(), attrs.Size, attrs.LastWriteTimeUtc);
            }
            catch (SftpPermissionDeniedException ex)
            {
                throw new RemotePermissionDeniedException($"Permission denied while reading '{remotePath}'.", ex);
            }
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<string> ReadTailTextAsync(string remotePath, long maxBytes = 128 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

        var client = await GetConnectedClientAsync(cancellationToken);

        return await RunWithSftpLockAsync(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var attrs = client.GetAttributes(remotePath);
                if (attrs.Size == 0)
                {
                    return string.Empty;
                }

                long offset = Math.Max(0, attrs.Size - maxBytes);
                using var remoteStream = client.OpenRead(remotePath);
                if (offset > 0)
                {
                    remoteStream.Seek(offset, SeekOrigin.Begin);
                }

                using var memory = new MemoryStream();
                var buffer = new byte[16 * 1024];
                int bytesRead;
                while ((bytesRead = remoteStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    memory.Write(buffer, 0, bytesRead);
                }

                string text = System.Text.Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
                if (offset > 0)
                {
                    int newlineIndex = text.IndexOf('\n');
                    if (newlineIndex >= 0)
                    {
                        text = text[(newlineIndex + 1)..];
                    }
                }

                return text;
            }
            catch (SftpPermissionDeniedException ex)
            {
                throw new RemotePermissionDeniedException($"Permission denied while reading '{remotePath}'.", ex);
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Resolves a safe, non-destructive remote syntax check command for supported file types, or <c>null</c> if unsupported.
    /// </summary>
    public static string? ResolveValidatorCommand(string remotePath)
    {
        if (string.IsNullOrWhiteSpace(remotePath))
        {
            return null;
        }

        string safePath = EscapeShellArg(remotePath);
        string fileName = Path.GetFileName(remotePath);
        string ext = Path.GetExtension(remotePath);

        if (ext.Equals(".sh", StringComparison.OrdinalIgnoreCase) || ext.Equals(".bash", StringComparison.OrdinalIgnoreCase))
        {
            return $"if command -v bash >/dev/null 2>&1; then bash -n '{safePath}'; else exit 127; fi";
        }

        if (ext.Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            return $"if command -v jq >/dev/null 2>&1; then jq empty '{safePath}'; elif command -v python3 >/dev/null 2>&1; then python3 -m json.tool '{safePath}' >/dev/null; else exit 127; fi";
        }

        if (fileName.Equals("nginx.conf", StringComparison.OrdinalIgnoreCase) ||
            (remotePath.Contains("/etc/nginx/", StringComparison.OrdinalIgnoreCase) && ext.Equals(".conf", StringComparison.OrdinalIgnoreCase)))
        {
            return "if command -v nginx >/dev/null 2>&1; then nginx -t; else exit 127; fi";
        }

        if (ext.Equals(".service", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".timer", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".socket", StringComparison.OrdinalIgnoreCase))
        {
            return $"if command -v systemd-analyze >/dev/null 2>&1; then systemd-analyze verify '{safePath}'; else exit 127; fi";
        }

        if (fileName.Equals("docker-compose.yml", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("docker-compose.yaml", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("compose.yml", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("compose.yaml", StringComparison.OrdinalIgnoreCase))
        {
            return $"if command -v docker >/dev/null 2>&1; then docker compose -f '{safePath}' config -q; else exit 127; fi";
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<(bool Success, string Output)?> ValidateRemoteFileAsync(string remotePath, CancellationToken cancellationToken = default)
    {
        string? commandText = ResolveValidatorCommand(remotePath);
        if (commandText == null)
        {
            return null;
        }

        _ = await GetConnectedClientAsync(cancellationToken);

        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            (bool Success, string Output)? outcome = null;

            WithSshClient(sshClient =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var cmd = sshClient.CreateCommand(commandText);
                cmd.CommandTimeout = TimeSpan.FromSeconds(60);
                string stdout = cmd.Execute();

                if (cmd.ExitStatus == 127)
                {
                    outcome = null;
                    return;
                }

                string trimmedErr = (cmd.Error ?? string.Empty).Trim();
                string trimmedOut = (stdout ?? string.Empty).Trim();
                string combinedOutput;
                if (trimmedErr.Length == 0)
                {
                    combinedOutput = trimmedOut;
                }
                else if (trimmedOut.Length == 0)
                {
                    combinedOutput = trimmedErr;
                }
                else
                {
                    combinedOutput = $"{trimmedErr}\n{trimmedOut}";
                }

                outcome = (cmd.ExitStatus == 0, combinedOutput);
            });

            return outcome;
        }, cancellationToken);
    }

    /// <summary>
    /// Default maximum file size (10 MB) allowed when opening a remote text file in memory.
    /// </summary>
    public const long MaxEditableTextFileBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Validates that a remote text file does not exceed the configured in-memory limit.
    /// </summary>
    public static void ValidateTextFileSize(long fileSizeBytes, long maxBytes)
    {
        if (fileSizeBytes > maxBytes)
        {
            throw new InvalidOperationException(
                $"Remote file size ({fileSizeBytes} bytes) exceeds the maximum editable limit ({maxBytes} bytes).");
        }
    }

    /// <inheritdoc />
    public async Task WriteTextFileAsync(string remotePath, string content, string? sudoPassword = null)
    {
        var client = await GetConnectedClientAsync();

        var bytes = System.Text.Encoding.UTF8.GetBytes(content);

        if (string.IsNullOrEmpty(sudoPassword))
        {
            await RunWithSftpLockAsync(() =>
            {
                using var stream = new MemoryStream(bytes);
                client.UploadFile(stream, remotePath);
            });
            return;
        }

        await Task.Run(() =>
        {
            WithSshClient(sshClient =>
            {
                string safePath = EscapeShellArg(remotePath);
                using var cmd = sshClient.CreateCommand($"sudo -k -S -p '' tee '{safePath}' > /dev/null");
                cmd.CommandTimeout = TimeSpan.FromSeconds(60);
                using (var inStream = cmd.CreateInputStream())
                {
                    byte[] passwordBytes = System.Text.Encoding.UTF8.GetBytes(sudoPassword + "\n");
                    try
                    {
                        inStream.Write(passwordBytes, 0, passwordBytes.Length);
                        inStream.Write(bytes, 0, bytes.Length);
                        inStream.Flush();
                    }
                    finally
                    {
                        Array.Clear(passwordBytes, 0, passwordBytes.Length);
                    }
                }

                string result = cmd.Execute();
                if (cmd.ExitStatus != 0)
                {
                    string combinedError = ((cmd.Error ?? string.Empty) + "\n" + (result ?? string.Empty)).Trim();
                    throw new UnauthorizedAccessException($"Échec de l'élévation sudo (code {cmd.ExitStatus}):\n{combinedError}");
                }
            });
        });
    }

    /// <inheritdoc />
    public async Task WriteTextDocumentAsync(string remotePath, RemoteTextDocument document, string? sudoPassword = null, bool atomic = true, bool createBackup = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        var client = await GetConnectedClientAsync(cancellationToken);
        byte[] bytes = RemoteTextDocument.Encode(document);

        if (string.IsNullOrEmpty(sudoPassword))
        {
            await RunWithSftpLockAsync(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteDirectSftp(client, remotePath, bytes, atomic, createBackup, cancellationToken);
            }, cancellationToken);
            return;
        }

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteWithSudo(remotePath, bytes, sudoPassword, atomic, createBackup, cancellationToken);
        }, cancellationToken);
    }

    private static void WriteDirectSftp(SftpClient client, string remotePath, byte[] bytes, bool atomic, bool createBackup, CancellationToken cancellationToken)
    {
        try
        {
            if (createBackup)
            {
                TryCreateBackupSftp(client, remotePath, cancellationToken);
            }

            if (!atomic)
            {
                using var directStream = new MemoryStream(bytes);
                client.UploadFile(directStream, remotePath, canOverride: true);
                return;
            }

            string tempPath = remotePath + $".nexusterm.{Guid.NewGuid():N}.tmp";
            bool tempUploaded = false;
            try
            {
                using var tempStream = new MemoryStream(bytes);
                client.UploadFile(tempStream, tempPath, canOverride: true);
                tempUploaded = true;
                cancellationToken.ThrowIfCancellationRequested();
                ReplaceFileAtomically(client, tempPath, remotePath);
            }
            catch (SftpPermissionDeniedException)
            {
                TryDeleteRemoteFile(client, tempPath);
                throw;
            }
            catch (OperationCanceledException)
            {
                TryDeleteRemoteFile(client, tempPath);
                throw;
            }
            catch (Exception)
            {
                TryDeleteRemoteFile(client, tempPath);
                if (!tempUploaded)
                {
                    throw;
                }

                using var fallbackStream = new MemoryStream(bytes);
                client.UploadFile(fallbackStream, remotePath, canOverride: true);
            }
        }
        catch (SftpPermissionDeniedException ex)
        {
            throw new RemotePermissionDeniedException($"Permission denied while writing '{remotePath}'.", ex);
        }
    }

    private void WriteWithSudo(string remotePath, byte[] bytes, string sudoPassword, bool atomic, bool createBackup, CancellationToken cancellationToken)
    {
        WithSshClient(sshClient =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            string safePath = EscapeShellArg(remotePath);
            string safeTempPath = EscapeShellArg(remotePath + $".nexusterm.{Guid.NewGuid():N}.tmp");
            string backupPrefix = createBackup
                ? "if [ -f \"$1\" ]; then cp -p \"$1\" \"$1.bak\" 2>/dev/null || true; fi; "
                : string.Empty;

            string commandText = atomic
                ? $"sudo -k -S -p '' sh -c '{backupPrefix}cat > \"$2\" && mv -f \"$2\" \"$1\" || {{ s=$?; rm -f \"$2\"; exit $s; }}' _ '{safePath}' '{safeTempPath}'"
                : $"sudo -k -S -p '' sh -c '{backupPrefix}cat > \"$1\"' _ '{safePath}'";

            using var cmd = sshClient.CreateCommand(commandText);
            cmd.CommandTimeout = TimeSpan.FromSeconds(60);
            using (var inStream = cmd.CreateInputStream())
            {
                byte[] passwordBytes = System.Text.Encoding.UTF8.GetBytes(sudoPassword + "\n");
                try
                {
                    inStream.Write(passwordBytes, 0, passwordBytes.Length);
                    inStream.Write(bytes, 0, bytes.Length);
                    inStream.Flush();
                }
                finally
                {
                    Array.Clear(passwordBytes, 0, passwordBytes.Length);
                }
            }

            string result = cmd.Execute();
            if (cmd.ExitStatus != 0)
            {
                string combinedError = ((cmd.Error ?? string.Empty) + "\n" + (result ?? string.Empty)).Trim();
                bool isPasswordError =
                    combinedError.Contains("incorrect password", StringComparison.OrdinalIgnoreCase) ||
                    combinedError.Contains("sorry, try again", StringComparison.OrdinalIgnoreCase) ||
                    combinedError.Contains("authentication failure", StringComparison.OrdinalIgnoreCase);

                string errorMsg = isPasswordError
                    ? "Mot de passe sudo incorrect."
                    : $"Échec de l'élévation sudo (code {cmd.ExitStatus}):\n{combinedError}";

                throw new UnauthorizedAccessException(errorMsg);
            }
        });
    }

    private static void TryCreateBackupSftp(SftpClient client, string remotePath, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!client.Exists(remotePath))
            {
                return;
            }

            string backupPath = remotePath + ".bak";
            using var source = client.OpenRead(remotePath);
            using var destination = client.Open(backupPath, FileMode.Create, FileAccess.Write);
            source.CopyTo(destination);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Backup is best-effort and must not block saving the primary file.
        }
    }

    private static void ReplaceFileAtomically(SftpClient client, string tempPath, string remotePath)
    {
        try
        {
            client.RenameFile(tempPath, remotePath, isPosix: true);
        }
        catch (SftpPermissionDeniedException)
        {
            throw;
        }
        catch (Exception)
        {
            string? backupPath = null;
            if (client.Exists(remotePath))
            {
                backupPath = remotePath + $".bak.{Guid.NewGuid():N}";
                client.RenameFile(remotePath, backupPath);
            }

            try
            {
                client.RenameFile(tempPath, remotePath);
            }
            catch
            {
                if (backupPath != null)
                {
                    try
                    {
                        client.RenameFile(backupPath, remotePath);
                    }
                    catch
                    {
                        // Best-effort rollback of original file.
                    }
                }

                throw;
            }

            if (backupPath != null)
            {
                TryDeleteRemoteFile(client, backupPath);
            }
        }
    }

    private static void TryDeleteRemoteFile(SftpClient client, string path)
    {
        try
        {
            if (client.Exists(path))
            {
                client.DeleteFile(path);
            }
        }
        catch
        {
            // Best-effort cleanup for temporary upload file.
        }
    }

    /// <inheritdoc />
    public async Task DeleteDirectoryAsync(string remotePath)
    {
        var client = await GetConnectedClientAsync();

        await RunWithSftpLockAsync(() => client.DeleteDirectory(remotePath));
    }

    /// <inheritdoc />
    public async Task CreateDirectoryAsync(string remotePath, string? sudoPassword = null)
    {
        var client = await GetConnectedClientAsync();

        if (string.IsNullOrEmpty(sudoPassword))
        {
            await RunWithSftpLockAsync(() => client.CreateDirectory(remotePath));
            return;
        }

        await Task.Run(() =>
        {
            WithSshClient(sshClient =>
            {
                string safePath = EscapeShellArg(remotePath);
                RunSudoCommand(sshClient, $"mkdir '{safePath}'", sudoPassword);
            });
        });
    }

    /// <inheritdoc />
    public async Task RenameAsync(string oldPath, string newPath, string? sudoPassword = null)
    {
        var client = await GetConnectedClientAsync();

        if (string.IsNullOrEmpty(sudoPassword))
        {
            await RunWithSftpLockAsync(() => client.RenameFile(oldPath, newPath));
            return;
        }

        await Task.Run(() =>
        {
            WithSshClient(sshClient =>
            {
                string safeOldPath = EscapeShellArg(oldPath);
                string safeNewPath = EscapeShellArg(newPath);
                RunSudoCommand(sshClient, $"mv '{safeOldPath}' '{safeNewPath}'", sudoPassword);
            });
        });
    }

    /// <inheritdoc />
    public async Task<List<RemoteFileDto>> SearchFilesAsync(string searchPattern, string startPath)
    {
        var client = await GetConnectedClientAsync();

        return await Task.Run(() =>
        {
            var result = new List<RemoteFileDto>();

            WithSshClient(sshClient =>
            {
                string safePath = EscapeShellArg(startPath);
                string matchPattern = searchPattern;

                // Handle wildcards: if the user did not specify any wildcard, wrap with * to match "contains"
                if (!matchPattern.Contains("*") && !matchPattern.Contains("?"))
                {
                    matchPattern = $"*{matchPattern}*";
                }
                string safePattern = EscapeShellArg(matchPattern);

                // Try to get detailed files using find + stat (compatible with standard Linux systems)
                // Prints: type|size|mtime|path
                string cmdStr = $"find '{safePath}' -name '{safePattern}' -exec stat -c \"%F|%s|%Y|%n\" {{}} + 2>/dev/null | head -n 250";
                using var cmd = sshClient.RunCommand(cmdStr);

                if (cmd.ExitStatus == 0 && !string.IsNullOrWhiteSpace(cmd.Result))
                {
                    var lines = cmd.Result.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines)
                    {
                        var parts = line.Split('|');
                        if (parts.Length < 4)
                        {
                            continue;
                        }

                        string typeStr = parts[0];
                        long size = 0;
                        long.TryParse(parts[1], out size);

                        long epoch = 0;
                        long.TryParse(parts[2], out epoch);
                        DateTime lastWrite = epoch > 0
                            ? DateTime.UnixEpoch.AddSeconds(epoch).ToLocalTime()
                            : DateTime.Now;

                        // Rejoin path in case it contains '|' character
                        string fullPath = string.Join("|", parts.Skip(3));
                        var name = Path.GetFileName(fullPath);
                        if (string.IsNullOrEmpty(name))
                        {
                            name = fullPath;
                        }

                        bool isDir = typeStr.Contains("directory", StringComparison.OrdinalIgnoreCase);

                        result.Add(new RemoteFileDto
                        {
                            Name = name,
                            FullPath = fullPath,
                            IsDirectory = isDir,
                            Length = size,
                            LastWriteTime = lastWrite
                        });
                    }
                }

                // Fallback to simple find if the stat approach yielded nothing or failed
                if (result.Count == 0)
                {
                    string fallbackCmdStr = $"find '{safePath}' -name '{safePattern}' 2>/dev/null | head -n 250";
                    using var fallbackCmd = sshClient.RunCommand(fallbackCmdStr);
                    if (fallbackCmd.ExitStatus == 0 || !string.IsNullOrWhiteSpace(fallbackCmd.Result))
                    {
                        var lines = fallbackCmd.Result.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        foreach (var line in lines)
                        {
                            var trimmedPath = line.Trim();
                            if (string.IsNullOrEmpty(trimmedPath))
                            {
                                continue;
                            }

                            var name = Path.GetFileName(trimmedPath);
                            if (string.IsNullOrEmpty(name))
                            {
                                name = trimmedPath;
                            }

                            // We can't know for sure if it is a directory in fallback, 
                            // but we can query standard sftp attributes or guess.
                            // To be safe, we query attributes for the item to get accurate IsDirectory/Length/MTime
                            bool isDir = false;
                            long size = 0;
                            DateTime lastWrite = DateTime.Now;
                            try
                            {
                                var attrs = client.GetAttributes(trimmedPath);
                                isDir = attrs.IsDirectory;
                                size = attrs.Size;
                                lastWrite = attrs.LastWriteTime;
                            }
                            catch
                            {
                                // Fallback defaults
                            }

                            result.Add(new RemoteFileDto
                            {
                                Name = name,
                                FullPath = trimmedPath,
                                IsDirectory = isDir,
                                Length = size,
                                LastWriteTime = lastWrite
                            });
                        }
                    }
                }
            });

            return result.OrderBy(f => f.Name).ToList();
        });
    }

    /// <inheritdoc />
    public async Task<FileDetailsDto> GetFileDetailsAsync(string remotePath)
    {
        var client = await GetConnectedClientAsync();

        return await RunWithSftpLockAsync(() =>
        {
            var attributes = client.GetAttributes(remotePath);
            var name = Path.GetFileName(remotePath);
            if (string.IsNullOrEmpty(name))
            {
                name = remotePath;
            }

            bool isDirectory = attributes.IsDirectory;
            string permsStr = FormatPermissions(attributes);
            string octal = FormatOctalPermissions(attributes);

            return new FileDetailsDto
            {
                Name = name,
                FullPath = remotePath,
                IsDirectory = isDirectory,
                Length = attributes.Size,
                LastWriteTime = attributes.LastWriteTime,
                Permissions = $"{permsStr} ({octal})",
                Owner = attributes.UserId.ToString(),
                Group = attributes.GroupId.ToString()
            };
        });
    }

    /// <inheritdoc />
    public async Task ChangePermissionsAsync(string remotePath, string octalMode, bool recursive = false, string? owner = null, string? group = null, string? sudoPassword = null)
    {
        _ = await GetConnectedClientAsync();

        if (!System.Text.RegularExpressions.Regex.IsMatch(octalMode, "^[0-7]{3,4}\\z"))
        {
            throw new ArgumentException("Mode octal invalide (ex: 755 ou 0644).", nameof(octalMode));
        }

        if (!string.IsNullOrWhiteSpace(owner) && !System.Text.RegularExpressions.Regex.IsMatch(owner, "^[a-zA-Z0-9._-]+\\z"))
        {
            throw new ArgumentException("Nom de propriétaire invalide.", nameof(owner));
        }

        if (!string.IsNullOrWhiteSpace(group) && !System.Text.RegularExpressions.Regex.IsMatch(group, "^[a-zA-Z0-9._-]+\\z"))
        {
            throw new ArgumentException("Nom de groupe invalide.", nameof(group));
        }

        await Task.Run(() =>
        {
            WithSshClient(sshClient =>
            {
                string safePath = EscapeShellArg(remotePath);
                string rFlag = recursive ? "-R " : string.Empty;
                string chmodCmd = $"chmod {rFlag}{octalMode} '{safePath}'";

                if (string.IsNullOrEmpty(sudoPassword))
                {
                    using var cmd = sshClient.RunCommand(chmodCmd);
                    if (cmd.ExitStatus != 0)
                    {
                        throw new InvalidOperationException($"chmod a échoué: {cmd.Error}".Trim());
                    }
                }
                else
                {
                    RunSudoCommand(sshClient, chmodCmd, sudoPassword);
                }

                if (!string.IsNullOrWhiteSpace(owner) || !string.IsNullOrWhiteSpace(group))
                {
                    string target = string.IsNullOrWhiteSpace(group)
                        ? owner!.Trim()
                        : string.IsNullOrWhiteSpace(owner)
                            ? $":{group.Trim()}"
                            : $"{owner.Trim()}:{group.Trim()}";
                    string chownCmd = $"chown {rFlag}{target} '{safePath}'";

                    if (string.IsNullOrEmpty(sudoPassword))
                    {
                        using var cmd = sshClient.RunCommand(chownCmd);
                        if (cmd.ExitStatus != 0)
                        {
                            throw new InvalidOperationException($"chown a échoué: {cmd.Error}".Trim());
                        }
                    }
                    else
                    {
                        RunSudoCommand(sshClient, chownCmd, sudoPassword);
                    }
                }
            });
        });
    }

    /// <inheritdoc />
    public async Task<string> PreviewPermissionChangeAsync(string remotePath, bool recursive = true)
    {
        _ = await GetConnectedClientAsync();

        return await Task.Run(() =>
        {
            if (!recursive)
            {
                return $"1 élément ciblé :\n{remotePath}";
            }

            string preview = string.Empty;
            WithSshClient(sshClient =>
            {
                string safePath = EscapeShellArg(remotePath);
                using var countCmd = sshClient.RunCommand($"find '{safePath}' -maxdepth 10 2>/dev/null | wc -l");
                using var listCmd = sshClient.RunCommand($"find '{safePath}' -maxdepth 10 2>/dev/null | head -n 20");
                string count = (countCmd.Result ?? "0").Trim();
                string list = (listCmd.Result ?? string.Empty).Trim();
                preview = $"{count} élément(s) ciblé(s) :\n{list}";
            });
            return preview;
        });
    }

    private static string FormatPermissions(SftpFileAttributes attributes)
    {
        var mode = new char[10];
        mode[0] = attributes.IsDirectory ? 'd' : '-';
        mode[1] = attributes.OwnerCanRead ? 'r' : '-';
        mode[2] = attributes.OwnerCanWrite ? 'w' : '-';
        mode[3] = attributes.OwnerCanExecute ? 'x' : '-';
        mode[4] = attributes.GroupCanRead ? 'r' : '-';
        mode[5] = attributes.GroupCanWrite ? 'w' : '-';
        mode[6] = attributes.GroupCanExecute ? 'x' : '-';
        mode[7] = attributes.OthersCanRead ? 'r' : '-';
        mode[8] = attributes.OthersCanWrite ? 'w' : '-';
        mode[9] = attributes.OthersCanExecute ? 'x' : '-';
        return new string(mode);
    }

    private static string FormatOctalPermissions(SftpFileAttributes attributes)
    {
        int owner = (attributes.OwnerCanRead ? 4 : 0) + (attributes.OwnerCanWrite ? 2 : 0) + (attributes.OwnerCanExecute ? 1 : 0);
        int group = (attributes.GroupCanRead ? 4 : 0) + (attributes.GroupCanWrite ? 2 : 0) + (attributes.GroupCanExecute ? 1 : 0);
        int others = (attributes.OthersCanRead ? 4 : 0) + (attributes.OthersCanWrite ? 2 : 0) + (attributes.OthersCanExecute ? 1 : 0);
        return $"{owner}{group}{others}";
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Disconnect();
        }
        catch { /* Ignore errors during disconnect on dispose */ }
        finally
        {
            _connectionPassword?.Dispose();
            _connectionPassword = null;
            _client?.Dispose();
            _client = null;
            _connectLock.Dispose();
            _sftpOpLock.Dispose();
        }
    }
}

