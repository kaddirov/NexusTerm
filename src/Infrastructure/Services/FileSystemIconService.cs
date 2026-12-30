// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: FileSystemIconService.cs
// Layer: Infrastructure
// Responsibility: Manages icon storage and resolution
// =====================================================================

using NexusTerm.Application.Interfaces;

namespace NexusTerm.Infrastructure.Services;

/// <summary>
/// Implements icon management using the local filesystem.
/// </summary>
public sealed class FileSystemIconService : IIconService
{
    private static string IconsDirectory => NexusTerm.Domain.Common.AppDataPaths.IconsDirectory;

    private readonly Dictionary<string, string> _internalIcons = new()
    {
        { "internal:connection", "pack://application:,,,/Resources/Icons/connection.png" },
        { "internal:ssh", "pack://application:,,,/Resources/Icons/ssh.png" },
        { "internal:rdp", "pack://application:,,,/Resources/Icons/rdp.png" },
        { "internal:linux", "pack://application:,,,/Resources/Icons/linux.png" },
        { "internal:windows", "pack://application:,,,/Resources/Icons/windows.png" },
        { "internal:server", "pack://application:,,,/Resources/Icons/server.png" },
        { "internal:folder", "pack://application:,,,/Resources/Icons/folder.png" }
    };

    private readonly Dictionary<string, string> _userIconsCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _cacheLock = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="FileSystemIconService"/> class.
    /// </summary>
    public FileSystemIconService()
    {
        if (!Directory.Exists(IconsDirectory))
        {
            Directory.CreateDirectory(IconsDirectory);
        }

        RefreshCache();
    }

    private void RefreshCache()
    {
        lock (_cacheLock)
        {
            _userIconsCache.Clear();
            if (Directory.Exists(IconsDirectory))
            {
                var userFiles = Directory.GetFiles(IconsDirectory, "*.*")
                    .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".ico", StringComparison.OrdinalIgnoreCase));

                foreach (var file in userFiles)
                {
                    string key = $"user:{Path.GetFileNameWithoutExtension(file)}";
                    _userIconsCache[key] = file;
                }
            }
        }
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<string>> GetAvailableIconsAsync()
    {
        var keys = new List<string>(_internalIcons.Keys);

        lock (_cacheLock)
        {
            keys.AddRange(_userIconsCache.Keys);
        }

        return await Task.FromResult<IEnumerable<string>>(keys);
    }

    /// <inheritdoc/>
    public async Task<string> GetIconPathAsync(string iconKey)
    {
        if (string.IsNullOrWhiteSpace(iconKey))
        {
            return _internalIcons["internal:connection"];
        }

        if (iconKey.StartsWith("internal:"))
        {
            return _internalIcons.TryGetValue(iconKey, out var path)
                ? path
                : _internalIcons["internal:connection"];
        }

        if (iconKey.StartsWith("user:"))
        {
            lock (_cacheLock)
            {
                if (_userIconsCache.TryGetValue(iconKey, out var path))
                {
                    return path;
                }
            }
        }

        return await Task.FromResult(_internalIcons["internal:connection"]);
    }

    /// <inheritdoc/>
    public async Task<string> RegisterUserIconAsync(string sourceFilePath)
    {
        if (!File.Exists(sourceFilePath))
        {
            throw new FileNotFoundException("Source icon file not found.", sourceFilePath);
        }

        string fileName = Path.GetFileName(sourceFilePath);
        string destPath = Path.Combine(IconsDirectory, fileName);

        await Task.Run(() => File.Copy(sourceFilePath, destPath, true));

        string key = $"user:{Path.GetFileNameWithoutExtension(fileName)}";
        lock (_cacheLock)
        {
            _userIconsCache[key] = destPath;
        }

        return key;
    }

    /// <inheritdoc/>
    public async Task DeleteUserIconAsync(string iconKey)
    {
        if (iconKey.StartsWith("user:"))
        {
            string? file = null;
            lock (_cacheLock)
            {
                if (_userIconsCache.TryGetValue(iconKey, out var path))
                {
                    file = path;
                    _userIconsCache.Remove(iconKey);
                }
            }

            if (file != null && File.Exists(file))
            {
                await Task.Run(() => File.Delete(file));
            }
        }
    }

    /// <inheritdoc/>
    public async Task<string> RenameUserIconAsync(string iconKey, string newName)
    {
        if (!iconKey.StartsWith("user:"))
        {
            throw new ArgumentException("Only user icons can be renamed.", nameof(iconKey));
        }

        string? oldFile = null;
        lock (_cacheLock)
        {
            if (_userIconsCache.TryGetValue(iconKey, out var path))
            {
                oldFile = path;
            }
        }

        if (oldFile == null || !File.Exists(oldFile))
        {
            throw new FileNotFoundException("User icon file not found.", iconKey);
        }

        string directory = Path.GetDirectoryName(oldFile)!;
        string extension = Path.GetExtension(oldFile);

        // Clean newName to prevent path traversal or invalid characters
        string safeName = string.Join("_", newName.Split(Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrWhiteSpace(safeName))
        {
            throw new ArgumentException("Invalid icon name.", nameof(newName));
        }

        string newFile = Path.Combine(directory, safeName + extension);

        if (File.Exists(newFile))
        {
            throw new InvalidOperationException("Un icône avec ce nom existe déjà.");
        }

        await Task.Run(() => File.Move(oldFile, newFile));

        RefreshCache();

        return $"user:{safeName}";
    }
}
