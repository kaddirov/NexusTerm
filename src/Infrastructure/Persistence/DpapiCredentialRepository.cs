// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: DpapiCredentialRepository.cs
// Layer: Infrastructure
// Responsibility: File-based credential persistence with DPAPI encryption
// Immutability: Stateless (service class)
// Thread Safety: Thread-Safe (file operations use locking)
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;

namespace NexusTerm.Infrastructure.Persistence;

/// <summary>
/// Implements file-based credential storage with ACL-protected files.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Infrastructure
/// </para>
/// <para>
/// <strong>Storage Model:</strong>
/// </para>
/// <list type="bullet">
///   <item>Location: %LOCALAPPDATA%\NexusTerm\Credentials\</item>
///   <item>Format: One JSON file per credential ({Guid}.cred)</item>
///   <item>ACL: Restricted to current user only</item>
///   <item>Password: Already DPAPI-encrypted before serialization</item>
/// </list>
/// </remarks>
public sealed class DpapiCredentialRepository : ICredentialRepository
{
    private static string CredentialsDirectory => NexusTerm.Domain.Common.AppDataPaths.CredentialsDirectory;
    
    private static readonly SemaphoreSlim _fileSemaphore = new SemaphoreSlim(1, 1);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, Credential> _cache = new();
    private bool _isCacheFullyLoaded;
    private readonly object _cacheLock = new();
    
    /// <summary>
    /// Initializes a new instance of the <see cref="DpapiCredentialRepository"/> class.
    /// </summary>
    public DpapiCredentialRepository()
    {
        // Ensure credentials directory exists
        if (!Directory.Exists(CredentialsDirectory))
        {
            Directory.CreateDirectory(CredentialsDirectory);
            ApplyDirectoryAcl(CredentialsDirectory);
        }
    }
    
    /// <inheritdoc/>
    public async Task<Credential> GetByIdAsync(Guid id)
    {
        if (_cache.TryGetValue(id, out var cached))
        {
            return cached;
        }

        string filePath = GetCredentialFilePath(id);
        
        await _fileSemaphore.WaitAsync();
        try
        {
            if (!File.Exists(filePath))
            {
                throw new CredentialNotFoundException(id);
            }
            
            string json = await File.ReadAllTextAsync(filePath);
            var dto = JsonSerializer.Deserialize<CredentialDto>(json);
            
            if (dto == null)
            {
                throw new InvalidOperationException($"Failed to deserialize credential file: {filePath}");
            }
            
            var credential = DtoToDomain(dto);
            _cache[id] = credential;
            return credential;
        }
        finally
        {
            _fileSemaphore.Release();
        }
    }
    
    /// <inheritdoc/>
    public async Task<IReadOnlyList<Credential>> GetByProtocolAsync(ProtocolType protocol)
    {
        var allCredentials = await GetAllAsync();
        return allCredentials
            .Where(c => c.SupportsProtocol(protocol))
            .ToList()
            .AsReadOnly();
    }
    
    /// <inheritdoc/>
    public async Task<IReadOnlyList<Credential>> GetAllAsync()
    {
        if (_isCacheFullyLoaded)
        {
            return _cache.Values.ToList().AsReadOnly();
        }

        if (!Directory.Exists(CredentialsDirectory))
        {
            return Array.Empty<Credential>();
        }
        
        var credentialFiles = Directory.GetFiles(CredentialsDirectory, "*.cred");
        
        var tasks = credentialFiles.Select(async filePath =>
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath);
                var dto = JsonSerializer.Deserialize<CredentialDto>(json);
                return dto != null ? DtoToDomain(dto) : null;
            }
            catch (Exception ex)
            {
                // Log but continue - don't fail entire operation for one corrupted file
                System.Diagnostics.Debug.WriteLine($"Warning: Failed to load credential from {filePath}: {ex.Message}");
                return null;
            }
        });
        
        var results = await Task.WhenAll(tasks);
        
        lock (_cacheLock)
        {
            if (!_isCacheFullyLoaded)
            {
                foreach (var cred in results.OfType<Credential>())
                {
                    _cache[cred.Id] = cred;
                }
                _isCacheFullyLoaded = true;
            }
        }

        return _cache.Values.ToList().AsReadOnly();
    }
    
    /// <inheritdoc/>
    public async Task<Guid> SaveAsync(Credential credential)
    {
        if (credential == null)
        {
            throw new ArgumentNullException(nameof(credential));
        }
        
        string filePath = GetCredentialFilePath(credential.Id);
        var dto = DomainToDto(credential);
        
        string tempFilePath = filePath + ".tmp";

        string json = JsonSerializer.Serialize(dto, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        
        await _fileSemaphore.WaitAsync();
        try
        {
            await File.WriteAllTextAsync(tempFilePath, json);
            ApplyFileAcl(tempFilePath);
            File.Move(tempFilePath, filePath, overwrite: true);
            _cache[credential.Id] = credential;
        }
        finally
        {
            _fileSemaphore.Release();
        }
        
        return credential.Id;
    }
    
    /// <inheritdoc/>
    public async Task DeleteAsync(Guid id)
    {
        string filePath = GetCredentialFilePath(id);
        
        if (!File.Exists(filePath))
        {
            throw new CredentialNotFoundException(id);
        }

        _cache.TryRemove(id, out _);
        
        await _fileSemaphore.WaitAsync();
        try
        {
            if (File.Exists(filePath))
            {
                SecureDeleteFile(filePath);
            }
        }
        finally
        {
            _fileSemaphore.Release();
        }
    }
    
    /// <inheritdoc/>
    public async Task<bool> ExistsAsync(string name)
    {
        var allCredentials = await GetAllAsync();
        return allCredentials.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
    
    // ─────────────────────────────────────────────────────────────────
    // Private Helpers
    // ─────────────────────────────────────────────────────────────────
    
    private static string GetCredentialFilePath(Guid id)
    {
        return Path.Combine(CredentialsDirectory, $"{id}.cred");
    }
    
    private static CredentialDto DomainToDto(Credential credential)
    {
        return new CredentialDto
        {
            Id = credential.Id,
            Name = credential.Name,
            Username = credential.Username,
            EncryptedPassword = Convert.ToBase64String(credential.EncryptedPassword),
            SupportedProtocols = (int)credential.SupportedProtocols,
            IconKey = credential.IconKey,
            PrivateKeyPath = credential.PrivateKeyPath,
            CreatedAt = credential.CreatedAt,
            LastUsedAt = credential.LastUsedAt
        };
    }
    
    private static Credential DtoToDomain(CredentialDto dto)
    {
        return new Credential(
            name: dto.Name,
            username: dto.Username,
            encryptedPassword: Convert.FromBase64String(dto.EncryptedPassword),
            supportedProtocols: (ProtocolType)dto.SupportedProtocols,
            iconKey: dto.IconKey,
            privateKeyPath: dto.PrivateKeyPath,
            id: dto.Id,
            createdAt: dto.CreatedAt,
            lastUsedAt: dto.LastUsedAt
        );
    }
    
    private static void ApplyDirectoryAcl(string directoryPath)
    {
        try
        {
            var dirInfo = new DirectoryInfo(directoryPath);
            var security = new DirectorySecurity();
            
            var currentUser = WindowsIdentity.GetCurrent();
            if (currentUser.User == null) return;
            
            // Grant full control to current user only
            var userRule = new FileSystemAccessRule(
                currentUser.User,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow
            );
            
            security.AddAccessRule(userRule);
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            
            dirInfo.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Warning: Failed to apply directory ACL: {ex.Message}");
        }
    }
    
    private static void ApplyFileAcl(string filePath)
    {
        try
        {
            var fileInfo = new FileInfo(filePath);
            var security = new FileSecurity();
            
            var currentUser = WindowsIdentity.GetCurrent();
            if (currentUser.User == null) return;
            
            // Grant full control to current user only
            var userRule = new FileSystemAccessRule(
                currentUser.User,
                FileSystemRights.FullControl,
                AccessControlType.Allow
            );
            
            security.AddAccessRule(userRule);
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            
            fileInfo.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Warning: Failed to apply file ACL: {ex.Message}");
        }
    }
    
    private static void SecureDeleteFile(string filePath)
    {
        // Overwrite file content with random data before deletion
        try
        {
            var fileInfo = new FileInfo(filePath);
            long fileSize = fileInfo.Length;
            
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Write))
            {
                byte[] randomData = new byte[Math.Min(fileSize, 4096)];
                Random.Shared.NextBytes(randomData);
                
                for (long offset = 0; offset < fileSize; offset += randomData.Length)
                {
                    int bytesToWrite = (int)Math.Min(randomData.Length, fileSize - offset);
                    fs.Write(randomData, 0, bytesToWrite);
                }
                
                fs.Flush();
            }
            
            // Now delete the file
            File.Delete(filePath);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Warning: Secure file deletion failed: {ex.Message}");
            // Fallback to normal deletion
            File.Delete(filePath);
        }
    }
    
    // ─────────────────────────────────────────────────────────────────
    // Serialization DTO
    // ─────────────────────────────────────────────────────────────────
    
    private sealed class CredentialDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string EncryptedPassword { get; set; } = string.Empty; // Base64
        public int SupportedProtocols { get; set; }
        public string IconKey { get; set; } = "internal:connection";
        public string? PrivateKeyPath { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastUsedAt { get; set; }
    }
}
