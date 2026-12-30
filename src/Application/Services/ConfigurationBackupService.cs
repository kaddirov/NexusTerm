using System.Security;
using System.Text.Json;
using NexusTerm.Application.DTOs.Backup;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace NexusTerm.Application.Services;

/// <summary>
/// Implements the configuration backup and restore logic.
/// </summary>
public sealed class ConfigurationBackupService : IConfigurationBackupService
{
    private static readonly JsonSerializerOptions IndentedSerializerOptions = new() { WriteIndented = true };

    private readonly ISessionRepository _sessionRepository;
    private readonly ICredentialRepository _credentialRepository;
    private readonly ISettingsRepository _settingsRepository;
    private readonly IDpapiVault _dpapiVault;
    private readonly IArchiveService _archiveService;
    private readonly IAesEncryptionService _aesService;
    private readonly ILogger<ConfigurationBackupService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfigurationBackupService"/> class.
    /// </summary>
    /// <param name="sessionRepository">Repository for remote sessions.</param>
    /// <param name="credentialRepository">Repository for user credentials.</param>
    /// <param name="settingsRepository">Repository for global settings.</param>
    /// <param name="dpapiVault">Vault service for DPAPI encryption/decryption.</param>
    /// <param name="archiveService">Service for bundling data in archives.</param>
    /// <param name="aesService">Service for AES encryption.</param>
    /// <param name="logger">Logger service.</param>
    public ConfigurationBackupService(
        ISessionRepository sessionRepository,
        ICredentialRepository credentialRepository,
        ISettingsRepository settingsRepository,
        IDpapiVault dpapiVault,
        IArchiveService archiveService,
        IAesEncryptionService aesService,
        ILogger<ConfigurationBackupService> logger)
    {
        _sessionRepository = sessionRepository;
        _credentialRepository = credentialRepository;
        _settingsRepository = settingsRepository;
        _dpapiVault = dpapiVault;
        _archiveService = archiveService;
        _aesService = aesService;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task ExportAsync(string filePath, string password, IReadOnlyCollection<Guid>? selectedCredentialIds = null)
    {
        _logger.LogInformation("Starting configuration export to '{FilePath}'", filePath);
        var sessions = await _sessionRepository.GetAllAsync();
        var credentials = await _credentialRepository.GetAllAsync();
        HashSet<Guid>? allowedIds = selectedCredentialIds != null ? new HashSet<Guid>(selectedCredentialIds) : null;
        var settings = _settingsRepository.LoadSettings();

        var exportDto = new ConfigurationExportDto
        {
            Version = "1.0",
            Settings = new SettingsExportDto
            {
                Theme = settings.Theme,
                ConnectionTimeout = settings.ConnectionTimeout,
                Ssh = new SshSettingsExportDto
                {
                    FontFamily = settings.Ssh.FontFamily,
                    FontSize = settings.Ssh.FontSize,
                    BackgroundColor = settings.Ssh.BackgroundColor,
                    ForegroundColor = settings.Ssh.ForegroundColor,
                    KnownHosts = new Dictionary<string, string>(settings.Ssh.KnownHosts)
                }
            }
        };

        foreach (var session in sessions)
        {
            exportDto.Sessions.Add(new SessionExportDto
            {
                Id = session.Id,
                Name = session.Name,
                Host = session.Host,
                Port = session.Port,
                Protocol = session.Protocol,
                CredentialId = session.CredentialId,
                IconKey = session.IconKey,
                FolderPath = session.FolderPath,
                UseLegacyMode = session.UseLegacyMode,
                Options = new Dictionary<string, string>(session.Options)
            });
        }

        var binaryFiles = new Dictionary<string, byte[]>();

        foreach (var cred in credentials)
        {
            if (allowedIds != null && !allowedIds.Contains(cred.Id))
            {
                exportDto.Credentials.Add(new CredentialExportDto
                {
                    Id = cred.Id,
                    Name = cred.Name,
                    Username = string.Empty,
                    PlaintextPassword = string.Empty,
                    SupportedProtocols = cred.SupportedProtocols,
                    IconKey = cred.IconKey
                });
                continue;
            }

            var credDto = new CredentialExportDto
            {
                Id = cred.Id,
                Name = cred.Name,
                Username = cred.Username,
                SupportedProtocols = cred.SupportedProtocols,
                IconKey = cred.IconKey
            };

            // Decrypt password for export
            using (var securePwd = await _dpapiVault.DecryptAsync(cred.EncryptedPassword))
            {
                IntPtr bstr = System.Runtime.InteropServices.Marshal.SecureStringToBSTR(securePwd);
                try
                {
                    credDto.PlaintextPassword = System.Runtime.InteropServices.Marshal.PtrToStringBSTR(bstr);
                }
                finally
                {
                    System.Runtime.InteropServices.Marshal.ZeroFreeBSTR(bstr);
                }
            }

            // Handle SSH Private Key
            if (!string.IsNullOrEmpty(cred.PrivateKeyPath) && File.Exists(cred.PrivateKeyPath))
            {
                string fileName = Path.GetFileName(cred.PrivateKeyPath);
                string uniqueFileName = $"{cred.Id}_{fileName}";
                credDto.PrivateKeyFileName = uniqueFileName;

                try
                {
                    byte[] keyContent = await File.ReadAllBytesAsync(cred.PrivateKeyPath);
                    // Encrypt private key content with AES-GCM using export password for defense-in-depth
                    byte[] encryptedKeyContent = _aesService.Encrypt(keyContent, password);
                    binaryFiles.Add(uniqueFileName, encryptedKeyContent);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to read or encrypt SSH private key file '{PrivateKeyPath}' during export", cred.PrivateKeyPath);
                }
            }

            exportDto.Credentials.Add(credDto);
        }

        // Bundle tree_order.json if it exists
        string treeOrderPath = NexusTerm.Domain.Common.AppDataPaths.TreeOrderFilePath;
        if (File.Exists(treeOrderPath))
        {
            try
            {
                byte[] treeOrderBytes = await File.ReadAllBytesAsync(treeOrderPath);
                binaryFiles.Add("tree_order.json", treeOrderBytes);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read tree_order.json during export");
            }
        }

        // Bundle folders.json if it exists
        string foldersPath = NexusTerm.Domain.Common.AppDataPaths.FoldersFilePath;
        if (File.Exists(foldersPath))
        {
            try
            {
                byte[] foldersBytes = await File.ReadAllBytesAsync(foldersPath);
                binaryFiles.Add("folders.json", foldersBytes);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read folders.json during export");
            }
        }

        // Bundle custom user icons if they exist
        string iconsDir = NexusTerm.Domain.Common.AppDataPaths.IconsDirectory;
        if (Directory.Exists(iconsDir))
        {
            try
            {
                var iconFiles = Directory.GetFiles(iconsDir, "*.*")
                    .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".ico", StringComparison.OrdinalIgnoreCase));
                foreach (var file in iconFiles)
                {
                    string fileName = Path.GetFileName(file);
                    string archiveKey = $"icon_{fileName}";
                    byte[] iconContent = await File.ReadAllBytesAsync(file);
                    if (!binaryFiles.ContainsKey(archiveKey))
                    {
                        binaryFiles.Add(archiveKey, iconContent);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read custom icons during export");
            }
        }

        string json = JsonSerializer.Serialize(exportDto, IndentedSerializerOptions);
        byte[] configBytes = System.Text.Encoding.UTF8.GetBytes(json);

        // Bundle (Zip)
        byte[] bundleData = _archiveService.CreateBundle(configBytes, binaryFiles);

        // Encrypt (AES)
        byte[] encryptedData = _aesService.Encrypt(bundleData, password);

        // Write to file
        await File.WriteAllBytesAsync(filePath, encryptedData);
        _logger.LogInformation("Successfully completed configuration export to '{FilePath}'", filePath);
    }

    /// <inheritdoc/>
    public async Task ImportAsync(string filePath, string password)
    {
        _logger.LogInformation("Starting configuration import from '{FilePath}'", filePath);
        try
        {
            byte[] encryptedData = await File.ReadAllBytesAsync(filePath);

            // Decrypt (AES)
            byte[] bundleData = _aesService.Decrypt(encryptedData, password);

            // De-bundle (Zip)
            var (configJson, binaryFiles) = _archiveService.ExtractBundle(bundleData);

            string json = System.Text.Encoding.UTF8.GetString(configJson);
            var importDto = JsonSerializer.Deserialize<ConfigurationExportDto>(json);

            if (importDto == null)
            {
                throw new InvalidOperationException("Failed to deserialize configuration.");
            }

            // Restore Settings
            var settings = _settingsRepository.LoadSettings();
            settings.Theme = importDto.Settings.Theme;
            settings.ConnectionTimeout = importDto.Settings.ConnectionTimeout;
            settings.Ssh.FontFamily = importDto.Settings.Ssh.FontFamily;
            settings.Ssh.FontSize = importDto.Settings.Ssh.FontSize;
            settings.Ssh.BackgroundColor = importDto.Settings.Ssh.BackgroundColor;
            settings.Ssh.ForegroundColor = importDto.Settings.Ssh.ForegroundColor;
            foreach (var host in importDto.Settings.Ssh.KnownHosts)
            {
                settings.Ssh.KnownHosts[host.Key] = host.Value;
            }
            // Setup local storage path for keys
            string appDataDir = NexusTerm.Domain.Common.AppDataPaths.SshKeysDirectory;
            var preparedKeys = new List<(string Path, byte[] Data)>();
            var preparedCredentials = new List<Credential>();
            if (!Directory.Exists(appDataDir))
            {
                Directory.CreateDirectory(appDataDir);
            }

            // Existing credentials and sessions are cleared only after all items are prepared below

            // Restore Credentials
            foreach (var credDto in importDto.Credentials)
            {
                if (string.IsNullOrWhiteSpace(credDto.Username))
                {
                    _logger.LogInformation("Skipping credential stub '{CredentialName}' ({CredentialId}) because username is empty", credDto.Name, credDto.Id);
                    continue;
                }

                string? localKeyPath = null;
                if (!string.IsNullOrEmpty(credDto.PrivateKeyFileName) && binaryFiles.TryGetValue(credDto.PrivateKeyFileName, out byte[]? keyData))
                {
                    // Sanitize filename to prevent path traversal
                    string safeFileName = Path.GetFileName(credDto.PrivateKeyFileName);
                    localKeyPath = Path.Combine(appDataDir, safeFileName);

                    byte[] decryptedKeyData;
                    try
                    {
                        // Decrypt key data using import password
                        decryptedKeyData = _aesService.Decrypt(keyData, password);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to decrypt private key '{PrivateKeyFileName}'", safeFileName);
                        throw;
                    }

                    preparedKeys.Add((localKeyPath, decryptedKeyData));
                }

                // Re-encrypt for current machine DPAPI
                byte[] encryptedPwd;
                using (var securePwd = new SecureString())
                {
                    if (credDto.PlaintextPassword != null)
                    {
                        foreach (char c in credDto.PlaintextPassword)
                        {
                            securePwd.AppendChar(c);
                        }
                    }
                    securePwd.MakeReadOnly();
                    encryptedPwd = await _dpapiVault.EncryptAsync(securePwd);
                }

                var cred = new Credential(
                    name: credDto.Name,
                    username: credDto.Username,
                    encryptedPassword: encryptedPwd,
                    supportedProtocols: credDto.SupportedProtocols,
                    iconKey: credDto.IconKey,
                    privateKeyPath: localKeyPath,
                    id: credDto.Id
                );

                preparedCredentials.Add(cred);
            }

            // Prepare Sessions in memory and then commit
            var preparedSessions = importDto.Sessions.Select(sessDto => new Session(
                name: sessDto.Name,
                host: sessDto.Host,
                port: sessDto.Port,
                protocol: sessDto.Protocol,
                id: sessDto.Id,
                credentialId: sessDto.CredentialId,
                iconKey: sessDto.IconKey,
                useLegacyMode: sessDto.UseLegacyMode,
                options: sessDto.Options,
                folderPath: sessDto.FolderPath
            )).ToList();

            _settingsRepository.SaveSettings(settings);

            foreach (var existingCred in await _credentialRepository.GetAllAsync())
            {
                await _credentialRepository.DeleteAsync(existingCred.Id);
            }
            foreach (var existingSession in await _sessionRepository.GetAllAsync())
            {
                await _sessionRepository.DeleteAsync(existingSession.Id);
            }

            foreach (var (keyPath, keyBytes) in preparedKeys)
            {
                await File.WriteAllBytesAsync(keyPath, keyBytes);
            }

            foreach (var cred in preparedCredentials)
            {
                await _credentialRepository.SaveAsync(cred);
            }

            foreach (var session in preparedSessions)
            {
                await _sessionRepository.SaveAsync(session);
            }

            // Restore tree_order.json and folders.json
            string targetTreeOrderPath = NexusTerm.Domain.Common.AppDataPaths.TreeOrderFilePath;
            string? treeDir = Path.GetDirectoryName(targetTreeOrderPath);
            if (!string.IsNullOrEmpty(treeDir) && !Directory.Exists(treeDir))
            {
                Directory.CreateDirectory(treeDir);
            }

            if (binaryFiles.TryGetValue("tree_order.json", out byte[]? treeOrderData))
            {
                await File.WriteAllBytesAsync(targetTreeOrderPath, treeOrderData);
            }

            string targetFoldersPath = NexusTerm.Domain.Common.AppDataPaths.FoldersFilePath;
            if (binaryFiles.TryGetValue("folders.json", out byte[]? foldersData))
            {
                await File.WriteAllBytesAsync(targetFoldersPath, foldersData);
            }

            // Restore custom icons if any
            string targetIconsDir = NexusTerm.Domain.Common.AppDataPaths.IconsDirectory;
            foreach (var binFile in binaryFiles)
            {
                if (binFile.Key.StartsWith("icon_"))
                {
                    string rawFileName = binFile.Key.Substring(5); // Remove "icon_"
                    string iconFileName = Path.GetFileName(rawFileName); // Sanitize path traversal
                    if (!Directory.Exists(targetIconsDir))
                    {
                        Directory.CreateDirectory(targetIconsDir);
                    }

                    string targetIconPath = Path.Combine(targetIconsDir, iconFileName);
                    await File.WriteAllBytesAsync(targetIconPath, binFile.Value);
                }
            }

            _logger.LogInformation("Successfully completed configuration import from '{FilePath}'", filePath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to import configuration from '{FilePath}'", filePath);
            throw;
        }
    }
}
