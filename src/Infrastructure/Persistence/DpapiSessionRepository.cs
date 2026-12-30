// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: DpapiSessionRepository.cs
// Layer: Infrastructure
// Responsibility: File-based session persistence.
// =====================================================================

using System.Security.AccessControl;
using System.Threading;
using System.Security.Principal;
using System.Security;
using System.Text.Json;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using NexusTerm.Domain.Security;

namespace NexusTerm.Infrastructure.Persistence;

/// <summary>
/// Implements file-based session storage with ACL-protected files and DPAPI encryption for options.
/// </summary>
public sealed class DpapiSessionRepository : ISessionRepository
{
    private readonly IDpapiVault _vault;
    private static string SessionsDirectory => NexusTerm.Domain.Common.AppDataPaths.SessionsDirectory;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, SessionDto> _cache = new();
    private volatile bool _isCacheFullyLoaded;
    private readonly object _cacheLock = new();

    /// <summary>Initializes a new instance of the <see cref="DpapiSessionRepository"/> class.</summary>
    public DpapiSessionRepository(IDpapiVault vault)
    {
        _vault = vault ?? throw new ArgumentNullException(nameof(vault));

        if (!Directory.Exists(SessionsDirectory))
        {
            Directory.CreateDirectory(SessionsDirectory);
            ApplyDirectoryAcl(SessionsDirectory);
        }
    }

    /// <inheritdoc/>
    public async Task<Session?> GetByIdAsync(Guid id)
    {
        if (_cache.TryGetValue(id, out var cachedDto))
        {
            return await DtoToDomainAsync(cachedDto, true);
        }

        string filePath = GetSessionFilePath(id);
        if (!File.Exists(filePath))
        {
            return null;
        }

        string json = await File.ReadAllTextAsync(filePath);
        var dto = JsonSerializer.Deserialize<SessionDto>(json);
        if (dto != null)
        {
            _cache[id] = dto;
            return await DtoToDomainAsync(dto, true);
        }
        return null;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<Session>> GetAllAsync(bool decryptOptions = true)
    {
        if (_isCacheFullyLoaded)
        {
            var cachedTasks = _cache.Values.Select(async dto => await DtoToDomainAsync(dto, decryptOptions));
            return await Task.WhenAll(cachedTasks);
        }

        if (!Directory.Exists(SessionsDirectory))
        {
            return Array.Empty<Session>();
        }

        var sessionFiles = Directory.GetFiles(SessionsDirectory, "*.sess");

        // Parallel load with degree of parallelism control
        using (var semaphore = new SemaphoreSlim(20))
        {
            var tasks = sessionFiles.Select(async file =>
            {
                await semaphore.WaitAsync();
                try
                {
                    string json = await File.ReadAllTextAsync(file);
                    var dto = JsonSerializer.Deserialize<SessionDto>(json);
                    return dto;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error loading session file '{file}': {ex.Message}");
                    return null;
                }
                finally
                {
                    semaphore.Release();
                }
            });

            var results = await Task.WhenAll(tasks);
            var validDtos = results.Where(d => d != null).Cast<SessionDto>().ToList();

            lock (_cacheLock)
            {
                if (!_isCacheFullyLoaded)
                {
                    foreach (var dto in validDtos)
                    {
                        _cache[dto.Id] = dto;
                    }
                    _isCacheFullyLoaded = true;
                }
            }

            var domainTasks = _cache.Values.Select(async dto => await DtoToDomainAsync(dto, decryptOptions));
            return await Task.WhenAll(domainTasks);
        }
    }

    /// <inheritdoc/>
    public async Task SaveAsync(Session session)
    {
        if (session == null)
        {
            throw new ArgumentNullException(nameof(session));
        }

        string filePath = GetSessionFilePath(session.Id);
        string tempFilePath = filePath + $".{Guid.NewGuid():N}.tmp";
        var dto = await DomainToDtoAsync(session);
        string json = JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true });

        // Atomic write using a temporary file and Move
        // This avoids the need for a global semaphore as the OS handles file locking
        await File.WriteAllTextAsync(tempFilePath, json);
        ApplyFileAcl(tempFilePath);

        if (File.Exists(filePath))
        {
            File.Replace(tempFilePath, filePath, null);
        }
        else
        {
            File.Move(tempFilePath, filePath);
        }

        _cache[session.Id] = dto;
    }

    /// <inheritdoc/>
    public Task DeleteAsync(Guid id)
    {
        string filePath = GetSessionFilePath(id);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
        _cache.TryRemove(id, out _);
        return Task.CompletedTask;
    }

    private static string GetSessionFilePath(Guid id) => Path.Combine(SessionsDirectory, $"{id}.sess");

    private async Task<SessionDto> DomainToDtoAsync(Session session)
    {
        var dto = new SessionDto
        {
            Id = session.Id,
            Name = session.Name,
            Host = session.Host,
            Port = session.Port,
            Protocol = (int)session.Protocol,
            CredentialId = session.CredentialId,
            IconKey = session.IconKey,
            FolderPath = session.FolderPath,
            UseLegacyMode = session.UseLegacyMode,
            CreatedAt = session.CreatedAt,
            LastConnectedAt = session.LastConnectedAt
        };

        if (session.Options != null && session.Options.Count > 0)
        {
            string optsJson = JsonSerializer.Serialize(session.Options);
            var secureString = new SecureString();
            foreach (char c in optsJson)
            {
                secureString.AppendChar(c);
            }

            secureString.MakeReadOnly();

            dto.EncryptedOptions = await _vault.EncryptAsync(secureString);
        }

        return dto;
    }

    private async Task<Session> DtoToDomainAsync(SessionDto dto, bool decryptOptions = true)
    {
        Dictionary<string, string>? options = dto.Options; // Fallback to unencrypted

        if (decryptOptions && dto.EncryptedOptions != null && dto.EncryptedOptions.Length > 0)
        {
            try
            {
                using var secureOptions = await _vault.DecryptAsync(dto.EncryptedOptions);
                options = secureOptions.UseAsUtf8Bytes(utf8Bytes => JsonSerializer.Deserialize<Dictionary<string, string>>(utf8Bytes));
            }
            catch
            {
                System.Diagnostics.Debug.WriteLine($"Failed to decrypt options for session {dto.Id}");
            }
        }

        return new Session(
            name: dto.Name,
            host: dto.Host,
            port: dto.Port,
            protocol: (ProtocolType)dto.Protocol,
            id: dto.Id,
            credentialId: dto.CredentialId,
            iconKey: dto.IconKey,
            useLegacyMode: dto.UseLegacyMode,
            options: options,
            folderPath: dto.FolderPath ?? string.Empty,
            createdAt: dto.CreatedAt,
            lastConnectedAt: dto.LastConnectedAt
        );
    }


    private static void ApplyDirectoryAcl(string directoryPath)
    {
        try
        {
            var directoryInfo = new DirectoryInfo(directoryPath);
            var security = directoryInfo.GetAccessControl();

            // Disable inheritance and remove inherited rules
            security.SetAccessRuleProtection(true, false);

            // Add access for current user only
            var currentUser = WindowsIdentity.GetCurrent().User;
            if (currentUser != null)
            {
                var rule = new FileSystemAccessRule(
                    currentUser,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow);

                security.ResetAccessRule(rule);
                directoryInfo.SetAccessControl(security);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to secure session directory: {ex.Message}");
        }
    }

    private static void ApplyFileAcl(string filePath)
    {
        try
        {
            var fileInfo = new FileInfo(filePath);
            var security = fileInfo.GetAccessControl();

            // Disable inheritance
            security.SetAccessRuleProtection(true, false);

            // Add access for current user only
            var currentUser = WindowsIdentity.GetCurrent().User;
            if (currentUser != null)
            {
                var rule = new FileSystemAccessRule(
                    currentUser,
                    FileSystemRights.FullControl,
                    AccessControlType.Allow);

                security.ResetAccessRule(rule);
                fileInfo.SetAccessControl(security);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to secure session file: {ex.Message}");
        }
    }

    private sealed class SessionDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; }
        public int Protocol { get; set; }
        public Guid? CredentialId { get; set; }
        public string IconKey { get; set; } = string.Empty;
        public string FolderPath { get; set; } = string.Empty;
        public bool UseLegacyMode { get; set; }
        public Dictionary<string, string>? Options { get; set; } // Legacy clear-text
        public byte[]? EncryptedOptions { get; set; } // Modern DPAPI encrypted
        public DateTime CreatedAt { get; set; }
        public DateTime? LastConnectedAt { get; set; }
    }
}
