using System.Security;
using NexusTerm.Application.DTOs;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Provides secure file transfer protocol capabilities for remote file management.
/// </summary>
public interface ISftpService : IDisposable
{
    /// <summary>Connects to the SFTP server.</summary>
    Task ConnectAsync(string host, int port, string username, SecureString password, string? privateKeyPath = null, TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default);

    /// <summary>Disconnects from the SFTP server.</summary>
    void Disconnect();

    /// <summary>Gets a value indicating whether the service is currently connected.</summary>
    bool IsConnected { get; }

    /// <summary>Gets the current working directory.</summary>
    string CurrentDirectory { get; }

    /// <summary>Gets the password used for the current connection, if any as a SecureString.</summary>
    SecureString? ConnectionPassword { get; }

    /// <summary>Gets a human-readable connection label (e.g. <c>user@host</c>), when connected.</summary>
    string? ConnectionDisplayName => null;

    /// <summary>Lists files and directories in the specified path.</summary>
    Task<List<RemoteFileDto>> ListDirectoryAsync(string path);

    /// <summary>Changes the current working directory.</summary>
    Task ChangeDirectoryAsync(string path);

    /// <summary>Downloads a remote file to a local path with optional progress reporting, cancellation, and resume offset.</summary>
    Task DownloadFileAsync(string remotePath, string localPath, Action<ulong>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default, long resumeOffset = 0);

    /// <summary>Uploads a local file to a remote path with optional progress reporting, cancellation, and resume offset.</summary>
    Task UploadFileAsync(string localPath, string remotePath, Action<ulong>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default, long resumeOffset = 0);

    /// <summary>Uploads a local directory recursively to a remote path.</summary>
    Task UploadDirectoryAsync(string localPath, string remotePath);

    /// <summary>Deletes a remote file.</summary>
    Task DeleteFileAsync(string remotePath);

    /// <summary>Creates a new empty remote file, optionally using sudo if permissions fail.</summary>
    Task CreateEmptyFileAsync(string remotePath, string? sudoPassword = null);

    /// <summary>Deletes a remote empty directory. To delete non-empty, use a recursive method if needed, or sudo.</summary>
    Task DeleteDirectoryAsync(string remotePath);

    /// <summary>Creates a new remote directory, optionally using sudo if permissions fail.</summary>
    Task CreateDirectoryAsync(string remotePath, string? sudoPassword = null);

    /// <summary>Renames a remote file or directory, optionally using sudo if permissions fail.</summary>
    Task RenameAsync(string oldPath, string newPath, string? sudoPassword = null);

    /// <summary>Reads the content of a remote file as text.</summary>
    Task<string> ReadTextFileAsync(string remotePath);

    /// <summary>Reads the content and encoding metadata of a remote file as a text document.</summary>
    Task<RemoteTextDocument> ReadTextDocumentAsync(string remotePath, System.Threading.CancellationToken cancellationToken = default);

    /// <summary>Reads the trailing portion of a remote file as UTF-8 text.</summary>
    Task<string> ReadTailTextAsync(string remotePath, long maxBytes = 128 * 1024, System.Threading.CancellationToken cancellationToken = default);

    /// <summary>Runs a non-destructive syntax check on a remote file when a validator is available.</summary>
    Task<(bool Success, string Output)?> ValidateRemoteFileAsync(string remotePath, System.Threading.CancellationToken cancellationToken = default);

    /// <summary>Writes text content to a remote file, optionally using sudo if permissions fail.</summary>
    Task WriteTextFileAsync(string remotePath, string content, string? sudoPassword = null);

    /// <summary>Writes a text document to a remote file, optionally using sudo, atomic replace, and a .bak backup.</summary>
    Task WriteTextDocumentAsync(string remotePath, RemoteTextDocument document, string? sudoPassword = null, bool atomic = true, bool createBackup = false, System.Threading.CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches for files and directories on the remote server starting from the specified path.
    /// </summary>
    Task<List<RemoteFileDto>> SearchFilesAsync(string searchPattern, string startPath);

    /// <summary>
    /// Gets detailed information for a remote file or directory, including Unix permissions.
    /// </summary>
    Task<FileDetailsDto> GetFileDetailsAsync(string remotePath);

    /// <summary>
    /// Changes Unix permissions (chmod) and optionally owner/group (chown) on a remote path.
    /// </summary>
    Task ChangePermissionsAsync(string remotePath, string octalMode, bool recursive = false, string? owner = null, string? group = null, string? sudoPassword = null);

    /// <summary>
    /// Previews which files and directories would be affected by a recursive chmod/chown operation.
    /// </summary>
    Task<string> PreviewPermissionChangeAsync(string remotePath, bool recursive = true);
}


