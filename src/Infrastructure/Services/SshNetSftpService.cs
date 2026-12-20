using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading.Tasks;
using Renci.SshNet;
using Renci.SshNet.Sftp;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.Interfaces;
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

    private readonly System.Threading.SemaphoreSlim _connectLock = new(1, 1);

    private async Task EnsureConnectedAsync(System.Threading.CancellationToken cancellationToken = default)
    {
        if (_client != null && _client.IsConnected)
            return;

        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (_client != null && _client.IsConnected)
                return;

            if (string.IsNullOrEmpty(_host) || string.IsNullOrEmpty(_username) || _connectionPassword == null)
                return;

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

    private async Task ConnectInternalAsync(string host, int port, string username, SecureString password, string? privateKeyPath = null, TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default)
    {
        _host = host;
        _port = port;
        _username = username;
        _privateKeyPath = privateKeyPath;
        _timeout = timeout;

        var connectionTimeout = timeout ?? TimeSpan.FromSeconds(10);
        _connectionPassword?.Dispose();
        _connectionPassword = password.Copy();
        _connectionPassword.MakeReadOnly();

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
                    new PasswordAuthenticationMethod(username, password.ToNormalString()));
            }
            
            connectionInfo.Timeout = connectionTimeout;
            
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
            _client.Connect();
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

    /// <inheritdoc />
    public async Task<List<RemoteFileDto>> ListDirectoryAsync(string path)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        return await Task.Run(() =>
        {
            var files = _client.ListDirectory(path);
            var result = new List<RemoteFileDto>();
            
            foreach (var file in files)
            {
                // Skip current directory link
                if (file.Name == ".") continue;
                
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
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() =>
        {
            _client.ChangeDirectory(path);
        });
    }

    /// <inheritdoc />
    public async Task DownloadFileAsync(string remotePath, string localPath, Action<ulong>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var fileStream = File.Create(localPath);
            _client.DownloadFile(remotePath, fileStream, (transferred) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                progressCallback?.Invoke(transferred);
            });
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task UploadFileAsync(string localPath, string remotePath, Action<ulong>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default)
    {
        await EnsureConnectedAsync(cancellationToken);
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var fileStream = File.OpenRead(localPath);
            _client.UploadFile(fileStream, remotePath, (transferred) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                progressCallback?.Invoke(transferred);
            });
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task UploadDirectoryAsync(string localPath, string remotePath)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(async () =>
        {
            if (!_client.Exists(remotePath))
            {
                _client.CreateDirectory(remotePath);
            }

            foreach (string file in Directory.GetFiles(localPath))
            {
                string fileName = Path.GetFileName(file);
                string remoteFilePath = remotePath.EndsWith("/") ? remotePath + fileName : remotePath + "/" + fileName;
                using var fileStream = File.OpenRead(file);
                _client.UploadFile(fileStream, remoteFilePath);
            }

            foreach (string dir in Directory.GetDirectories(localPath))
            {
                string dirName = Path.GetFileName(dir);
                string remoteSubPath = remotePath.EndsWith("/") ? remotePath + dirName : remotePath + "/" + dirName;
                await UploadDirectoryAsync(dir, remoteSubPath);
            }
        });
    }

    /// <inheritdoc />
    public async Task DeleteFileAsync(string remotePath)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() =>
        {
            _client.DeleteFile(remotePath);
        });
    }

    private static void RunSudoCommand(SshClient sshClient, string commandText, string sudoPassword)
    {
        using var cmd = sshClient.CreateCommand($"sudo -S -p '' {commandText}");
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
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() =>
        {
            if (string.IsNullOrEmpty(sudoPassword))
            {
                // Direct SFTP create — works when the user owns the target directory
                using var fileStream = _client.Create(remotePath);
            }
            else
            {
                using var sshClient = new SshClient(_client.ConnectionInfo);
                sshClient.Connect();
                try
                {
                    string safePath = remotePath.Replace("'", "'\\''");
                    RunSudoCommand(sshClient, $"touch '{safePath}'", sudoPassword);
                }
                finally
                {
                    try { sshClient.Disconnect(); } catch { }
                }
            }
        });
    }

    /// <inheritdoc />
    public async Task<string> ReadTextFileAsync(string remotePath)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        return await Task.Run(() =>
        {
            var attrs = _client.GetAttributes(remotePath);
            ValidateTextFileSize(attrs.Size, MaxEditableTextFileBytes);

            using var stream = new MemoryStream();
            _client.DownloadFile(remotePath, stream);
            stream.Position = 0;
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return reader.ReadToEnd();
        });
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
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() =>
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(content);

            if (string.IsNullOrEmpty(sudoPassword))
            {
                using var stream = new MemoryStream(bytes);
                _client.UploadFile(stream, remotePath);
            }
            else
            {
                string contentB64 = Convert.ToBase64String(bytes);

                using var sshClient = new SshClient(_client.ConnectionInfo);
                sshClient.Connect();

                try
                {
                    string safePath = remotePath.Replace("'", "'\\''");
                    string subShellCmd = $"bash -c \"printf '%s' '{contentB64}' | base64 -d > '{safePath}'\"";
                    RunSudoCommand(sshClient, subShellCmd, sudoPassword);
                }
                finally
                {
                    try { sshClient.Disconnect(); } catch { }
                }
            }
        });
    }

    /// <inheritdoc />
    public async Task DeleteDirectoryAsync(string remotePath)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() => _client.DeleteDirectory(remotePath));
    }

    /// <inheritdoc />
    public async Task CreateDirectoryAsync(string remotePath, string? sudoPassword = null)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() =>
        {
            if (string.IsNullOrEmpty(sudoPassword))
            {
                _client.CreateDirectory(remotePath);
            }
            else
            {
                using var sshClient = new SshClient(_client.ConnectionInfo);
                sshClient.Connect();
                try
                {
                    string safePath = remotePath.Replace("'", "'\\''");
                    RunSudoCommand(sshClient, $"mkdir '{safePath}'", sudoPassword);
                }
                finally
                {
                    try { sshClient.Disconnect(); } catch { }
                }
            }
        });
    }

    /// <inheritdoc />
    public async Task RenameAsync(string oldPath, string newPath, string? sudoPassword = null)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        await Task.Run(() =>
        {
            if (string.IsNullOrEmpty(sudoPassword))
            {
                _client.RenameFile(oldPath, newPath);
            }
            else
            {
                using var sshClient = new SshClient(_client.ConnectionInfo);
                sshClient.Connect();
                try
                {
                    string safeOldPath = oldPath.Replace("'", "'\\''");
                    string safeNewPath = newPath.Replace("'", "'\\''");
                    RunSudoCommand(sshClient, $"mv '{safeOldPath}' '{safeNewPath}'", sudoPassword);
                }
                finally
                {
                    try { sshClient.Disconnect(); } catch { }
                }
            }
        });
    }

    /// <inheritdoc />
    public async Task<List<RemoteFileDto>> SearchFilesAsync(string searchPattern, string startPath)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        return await Task.Run(() =>
        {
            var result = new List<RemoteFileDto>();

            using var sshClient = new SshClient(_client.ConnectionInfo);
            sshClient.Connect();
            try
            {
                string safePath = startPath.Replace("'", "'\\''");
                string matchPattern = searchPattern;

                // Handle wildcards: if the user did not specify any wildcard, wrap with * to match "contains"
                if (!matchPattern.Contains("*") && !matchPattern.Contains("?"))
                {
                    matchPattern = $"*{matchPattern}*";
                }
                string safePattern = matchPattern.Replace("'", "'\\''");

                // Try to get detailed files using find + stat (compatible with standard Linux systems)
                // Prints: type|size|mtime|path
                string cmdStr = $"find '{safePath}' -name '{safePattern}' -exec stat -c \"%F|%s|%Y|%n\" {{}} + 2>/dev/null | head -n 250";
                var cmd = sshClient.RunCommand(cmdStr);
                
                if (cmd.ExitStatus == 0 && !string.IsNullOrWhiteSpace(cmd.Result))
                {
                    var lines = cmd.Result.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines)
                    {
                        var parts = line.Split('|');
                        if (parts.Length < 4) continue;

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
                        if (string.IsNullOrEmpty(name)) name = fullPath;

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
                    var fallbackCmd = sshClient.RunCommand(fallbackCmdStr);
                    if (fallbackCmd.ExitStatus == 0 || !string.IsNullOrWhiteSpace(fallbackCmd.Result))
                    {
                        var lines = fallbackCmd.Result.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        foreach (var line in lines)
                        {
                            var trimmedPath = line.Trim();
                            if (string.IsNullOrEmpty(trimmedPath)) continue;
                            var name = Path.GetFileName(trimmedPath);
                            if (string.IsNullOrEmpty(name)) name = trimmedPath;

                            // We can't know for sure if it is a directory in fallback, 
                            // but we can query standard sftp attributes or guess.
                            // To be safe, we query attributes for the item to get accurate IsDirectory/Length/MTime
                            bool isDir = false;
                            long size = 0;
                            DateTime lastWrite = DateTime.Now;
                            try
                            {
                                var attrs = _client.GetAttributes(trimmedPath);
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
            }
            finally
            {
                try { sshClient.Disconnect(); } catch { }
            }

            return result.OrderBy(f => f.Name).ToList();
        });
    }

    /// <inheritdoc />
    public async Task<FileDetailsDto> GetFileDetailsAsync(string remotePath)
    {
        await EnsureConnectedAsync();
        if (_client == null || !_client.IsConnected)
            throw new InvalidOperationException("SFTP client is not connected.");

        return await Task.Run(() =>
        {
            var attributes = _client.GetAttributes(remotePath);
            var name = Path.GetFileName(remotePath);
            if (string.IsNullOrEmpty(name)) name = remotePath;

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

    private string FormatPermissions(SftpFileAttributes attributes)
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

    private string FormatOctalPermissions(SftpFileAttributes attributes)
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
        }
    }
}

