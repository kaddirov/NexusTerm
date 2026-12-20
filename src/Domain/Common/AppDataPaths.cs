// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: AppDataPaths.cs
// Layer: Domain
// Responsibility: Centralized management of application data directory paths,
//                 supporting both Standard mode (%LOCALAPPDATA%/NexusTerm)
//                 and Portable mode (./Data or portable.dat trigger).
// =====================================================================

using System;
using System.IO;

namespace NexusTerm.Domain.Common;

/// <summary>
/// Provides centralized paths for application data, configuration, sessions,
/// credentials, and logs, with automatic support for Portable mode.
/// </summary>
public static class AppDataPaths
{
    private static readonly object _lock = new();
    private static string? _baseDataDirectory;
    private static bool? _isPortableMode;

    /// <summary>
    /// Gets whether the application is currently running in Portable mode.
    /// Portable mode is active if a folder named "Data" exists next to the executable,
    /// or if a file named "portable.dat" or ".portable" exists next to the executable.
    /// </summary>
    public static bool IsPortableMode
    {
        get
        {
            EnsureInitialized();
            return _isPortableMode!.Value;
        }
    }

    /// <summary>
    /// Gets the root base directory where all application data is stored.
    /// In Portable mode: {AppDir}\Data
    /// In Standard mode: %LOCALAPPDATA%\NexusTerm
    /// </summary>
    public static string BaseDataDirectory
    {
        get
        {
            EnsureInitialized();
            return _baseDataDirectory!;
        }
    }

    /// <summary>Directory for storing session files (*.sess).</summary>
    public static string SessionsDirectory => Path.Combine(BaseDataDirectory, "Sessions");

    /// <summary>Directory for storing credential files (*.cred).</summary>
    public static string CredentialsDirectory => Path.Combine(BaseDataDirectory, "Credentials");

    /// <summary>Directory for storing security entropy and cryptographic salt.</summary>
    public static string SecurityDirectory => Path.Combine(BaseDataDirectory, "Security");

    /// <summary>Directory for user logs.</summary>
    public static string LogsDirectory => Path.Combine(BaseDataDirectory, "Logs");

    /// <summary>Directory for custom icons.</summary>
    public static string IconsDirectory => Path.Combine(BaseDataDirectory, "Icons");

    /// <summary>Directory for SSH private keys.</summary>
    public static string SshKeysDirectory => Path.Combine(BaseDataDirectory, "SSHKeys");

    /// <summary>Directory for Multi-Core JIT profile optimization cache.</summary>
    public static string JitProfilesDirectory => Path.Combine(BaseDataDirectory, "JitProfiles");

    /// <summary>Directory for WebView2 user data cache.</summary>
    public static string WebView2UserDataDirectory => Path.Combine(BaseDataDirectory, "WebView2_UserData");

    /// <summary>File path for folder structure metadata (folders.json).</summary>
    public static string FoldersFilePath => Path.Combine(BaseDataDirectory, "folders.json");

    /// <summary>File path for backup folder structure metadata (folders.backup.json).</summary>
    public static string FoldersBackupFilePath => Path.Combine(BaseDataDirectory, "folders.backup.json");

    /// <summary>File path for tree order metadata (tree_order.json).</summary>
    public static string TreeOrderFilePath => Path.Combine(BaseDataDirectory, "tree_order.json");

    /// <summary>File path for application settings (settings.json).</summary>
    public static string SettingsFilePath => Path.Combine(BaseDataDirectory, "settings.json");

    /// <summary>File path for command library (commands.json).</summary>
    public static string CommandLibraryFilePath => Path.Combine(BaseDataDirectory, "commands.json");

    /// <summary>
    /// Initializes or resets the base data directory. Can also be called explicitly during startup or unit testing.
    /// </summary>
    public static void Initialize(string? customBaseDirectory = null)
    {
        lock (_lock)
        {
            if (!string.IsNullOrWhiteSpace(customBaseDirectory))
            {
                _baseDataDirectory = customBaseDirectory;
                _isPortableMode = true;
                return;
            }

            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            string localDataFolder = Path.Combine(appDir, "Data");
            string portableDatFile = Path.Combine(appDir, "portable.dat");
            string dotPortableFile = Path.Combine(appDir, ".portable");

            if (Directory.Exists(localDataFolder) || File.Exists(portableDatFile) || File.Exists(dotPortableFile))
            {
                _isPortableMode = true;
                _baseDataDirectory = localDataFolder;
            }
            else
            {
                _isPortableMode = false;
                _baseDataDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "NexusTerm");
            }
        }
    }

    private static void EnsureInitialized()
    {
        if (_baseDataDirectory == null || _isPortableMode == null)
        {
            Initialize();
        }
    }
}
