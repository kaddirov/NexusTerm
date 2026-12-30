// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: SecureAuditLogger.cs
// Layer: Infrastructure
// Responsibility: Tamper-evident security audit logging with HMAC integrity validation
// Immutability: Stateless (service class)
// Thread Safety: Thread-Safe (uses file locking)
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Security;
using NexusTerm.Infrastructure.Security;

namespace NexusTerm.Infrastructure.Logging;

/// <summary>
/// Implements tamper-evident audit logging for security events with HMAC integrity validation.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Infrastructure
/// </para>
/// <para>
/// <strong>Storage Model:</strong>
/// </para>
/// <list type="bullet">
///   <item>Location: %LOCALAPPDATA%\NexusTerm\Logs\</item>
///   <item>Format: audit_{yyyy-MM-dd}.log (one file per day)</item>
///   <item>Encoding: JSON lines (one event per line)</item>
///   <item>Rotation: Automatic daily rotation</item>
/// </list>
/// <para>
/// <strong>Security Features:</strong>
/// </para>
/// <list type="bullet">
///   <item>Each event includes timestamp, user SID, machine name</item>
///   <item>Cryptographic HMAC-SHA256 signature generated per entry using DPAPI-secured salt key</item>
///   <item>File append-only to prevent tampering</item>
///   <item>ACL restricted to current user</item>
/// </list>
/// </remarks>
public sealed class SecureAuditLogger : ISecureAuditLogger, IDisposable
{
    private static string LogsDirectory => NexusTerm.Domain.Common.AppDataPaths.LogsDirectory;
    private static int _retentionDays = 30;
    private static long _maxFileSizeBytes = 10L * 1024 * 1024; // 10 MB per file
    private static long _maxTotalDirectorySizeBytes = 100L * 1024 * 1024; // 100 MB total

    /// <summary>
    /// Updates log retention and size limits at runtime and runs cleanup.
    /// </summary>
    public static void ConfigureRetention(int retentionDays, int maxFileSizeMb, int maxTotalSizeMb)
    {
        _retentionDays = Math.Clamp(retentionDays, 1, 3650);
        _maxFileSizeBytes = Math.Clamp(maxFileSizeMb, 1, 1024) * 1024L * 1024L;
        _maxTotalDirectorySizeBytes = Math.Clamp(maxTotalSizeMb, 5, 10240) * 1024L * 1024L;
        CleanupOldLogs();
    }

    private static readonly object LogLock = new object();
    private readonly Channel<AuditLogEntry> _logChannel;
    private readonly SaltStorage _saltStorage;
    private readonly Task _writerTask;
    private int _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecureAuditLogger"/> class.
    /// </summary>
    public SecureAuditLogger(SaltStorage? saltStorage = null)
    {
        _saltStorage = saltStorage ?? new SaltStorage();

        if (!Directory.Exists(LogsDirectory))
        {
            Directory.CreateDirectory(LogsDirectory);
            ApplyDirectoryAcl(LogsDirectory);
        }

        CleanupOldLogs();

        // Bounded channel: caps memory usage if the disk stalls or fills up.
        // DropOldest keeps logging non-blocking for the UI at the cost of the
        // oldest queued entries under extreme backlog (never expected in practice).
        _logChannel = Channel.CreateBounded<AuditLogEntry>(new BoundedChannelOptions(capacity: 10_000)
        {
            SingleReader = true,
            AllowSynchronousContinuations = false,
            FullMode = BoundedChannelFullMode.DropOldest
        });

        _writerTask = Task.Run(ProcessLogQueueAsync);
    }

    /// <summary>
    /// Completes the audit log queue and waits briefly for pending entries to flush to disk.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _logChannel.Writer.TryComplete();
        try
        {
            _writerTask.Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex) when (ex is AggregateException or OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"Audit log flush interrupted: {ex.Message}");
        }
    }

    /// <inheritdoc/>
    public Task LogCredentialAccessAsync(Guid credentialId, string credentialName, string action)
    {
        var logEntry = new AuditLogEntry
        {
            Timestamp = DateTime.UtcNow,
            EventType = "CredentialAccess",
            CredentialId = credentialId,
            CredentialName = SecretRedactor.Redact(credentialName),
            Action = SecretRedactor.Redact(action),
            UserSid = GetCurrentUserSid(),
            MachineName = Environment.MachineName
        };

        return WriteLogEntryAsync(logEntry);
    }

    /// <inheritdoc/>
    public Task LogConnectionAttemptAsync(Guid credentialId, string protocol, string hostname, bool success)
    {
        var logEntry = new AuditLogEntry
        {
            Timestamp = DateTime.UtcNow,
            EventType = "ConnectionAttempt",
            CredentialId = credentialId,
            Protocol = SecretRedactor.Redact(protocol),
            Hostname = SecretRedactor.Redact(hostname),
            Success = success,
            UserSid = GetCurrentUserSid(),
            MachineName = Environment.MachineName
        };

        return WriteLogEntryAsync(logEntry);
    }

    /// <inheritdoc/>
    public Task LogDecryptionAsync(Guid credentialId)
    {
        var logEntry = new AuditLogEntry
        {
            Timestamp = DateTime.UtcNow,
            EventType = "PasswordDecryption",
            CredentialId = credentialId,
            UserSid = GetCurrentUserSid(),
            MachineName = Environment.MachineName
        };

        return WriteLogEntryAsync(logEntry);
    }

    // ─────────────────────────────────────────────────────────────────
    // Integrity Verification
    // ─────────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditLogRecord>> ReadAuditLogAsync(
        bool verifyIntegrity = true,
        int maxEntries = 500,
        CancellationToken cancellationToken = default)
    {
        int limit = Math.Clamp(maxEntries, 1, 10_000);
        var results = new List<AuditLogRecord>();

        if (!Directory.Exists(LogsDirectory))
        {
            return results;
        }

        byte[]? hmacKey = verifyIntegrity
            ? DeriveHmacKey(_saltStorage.GetOrCreateSalt())
            : null;

        var files = new DirectoryInfo(LogsDirectory)
            .GetFiles("audit_*.log")
            .OrderByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var lines = await ReadAllLinesSharedAsync(file.FullName, cancellationToken).ConfigureAwait(false);
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                results.Add(ParseAuditLine(line, file.Name, file.LastWriteTimeUtc, hmacKey));
                if (results.Count >= limit)
                {
                    return results;
                }
            }
        }

        return results;
    }

    private static async Task<List<string>> ReadAllLinesSharedAsync(
        string filePath,
        CancellationToken cancellationToken)
    {
        var lines = new List<string>();
        using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (true)
        {
            string? line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line == null)
            {
                break;
            }

            lines.Add(line);
        }

        return lines;
    }

    private static AuditLogRecord ParseAuditLine(
        string line,
        string sourceFile,
        DateTime fallbackTimestamp,
        byte[]? hmacKey)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<AuditLogEntry>(line);
            if (entry == null)
            {
                return new AuditLogRecord(
                    fallbackTimestamp,
                    "Corrupted",
                    "Entrée JSON vide ou invalide",
                    hmacKey != null ? false : null,
                    sourceFile);
            }

            bool? isValid = hmacKey != null ? VerifyEntryIntegrity(line, hmacKey) : null;
            return new AuditLogRecord(
                entry.Timestamp,
                entry.EventType,
                FormatDetails(entry),
                isValid,
                sourceFile);
        }
        catch (JsonException)
        {
            return new AuditLogRecord(
                fallbackTimestamp,
                "Corrupted",
                "Entrée JSON illisible ou tronquée",
                hmacKey != null ? false : null,
                sourceFile);
        }
    }

    private static string FormatDetails(AuditLogEntry entry)
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(entry.Action))
        {
            parts.Add(entry.Action);
        }

        if (!string.IsNullOrWhiteSpace(entry.CredentialName))
        {
            parts.Add($"Identifiant: {entry.CredentialName}");
        }

        if (!string.IsNullOrWhiteSpace(entry.Protocol))
        {
            parts.Add(entry.Protocol);
        }

        if (!string.IsNullOrWhiteSpace(entry.Hostname))
        {
            parts.Add(entry.Hostname);
        }

        if (entry.Success.HasValue)
        {
            parts.Add(entry.Success.Value ? "Succès" : "Échec");
        }

        if (entry.CredentialId.HasValue && parts.Count == 0)
        {
            parts.Add($"ID: {entry.CredentialId.Value}");
        }

        return string.Join(" | ", parts);
    }

    /// <summary>
    /// Computes the HMAC-SHA256 signature for an audit log entry.
    /// </summary>
    public static string ComputeHmac(AuditLogEntry entry, byte[] hmacKey)
    {
        string payload = $"{entry.Timestamp:O}|{entry.EventType}|{entry.CredentialId}|{entry.CredentialName}|{entry.Action}|{entry.Protocol}|{entry.Hostname}|{entry.Success}|{entry.UserSid}|{entry.MachineName}";
        using var hmac = new HMACSHA256(hmacKey);
        byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToBase64String(hash);
    }

    /// <summary>
    /// Validates the integrity of an audit log entry payload against its HMAC signature.
    /// </summary>
    public static bool VerifyEntryIntegrity(string jsonLine, byte[] hmacKey)
    {
        try
        {
            var entry = JsonSerializer.Deserialize<AuditLogEntry>(jsonLine);
            if (entry == null || string.IsNullOrWhiteSpace(entry.HmacSignature))
            {
                return false;
            }

            string expectedHmac = ComputeHmac(entry, hmacKey);
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(entry.HmacSignature),
                Encoding.UTF8.GetBytes(expectedHmac)
            );
        }
        catch
        {
            return false;
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Private Implementation
    // ─────────────────────────────────────────────────────────────────

    private Task WriteLogEntryAsync(AuditLogEntry entry)
    {
        _logChannel.Writer.TryWrite(entry);
        return Task.CompletedTask;
    }

    // ─────────────────────────────────────────────────────────────────
    // Key Derivation (crypto key separation)
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Domain separation label for HKDF — ensures the audit HMAC key is
    /// cryptographically independent from the DPAPI entropy key even though
    /// both derive from the same master salt.
    /// </summary>
    private const string HkdfInfo = "NexusTerm.AuditHmac.v1";

    /// <summary>
    /// Derives the audit HMAC key from the master salt using HKDF-SHA256.
    /// Never use the master salt directly as an HMAC key: each consumer must
    /// derive its own key via a distinct <c>info</c> label (key separation).
    /// </summary>
    /// <param name="masterSalt">The 32-byte master salt from <see cref="SaltStorage"/>.</param>
    /// <returns>A 32-byte HMAC-SHA256 key dedicated to audit logging.</returns>
    public static byte[] DeriveHmacKey(byte[] masterSalt)
    {
        ArgumentNullException.ThrowIfNull(masterSalt);
        if (masterSalt.Length < 16)
        {
            throw new ArgumentException("Master salt must be at least 16 bytes.", nameof(masterSalt));
        }

        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            ikm: masterSalt,
            outputLength: 32,
            salt: Encoding.UTF8.GetBytes(HkdfInfo),
            info: Encoding.UTF8.GetBytes(HkdfInfo));
    }

    private async Task ProcessLogQueueAsync()
    {
        var reader = _logChannel.Reader;
        try
        {
            byte[] hmacKey = DeriveHmacKey(_saltStorage.GetOrCreateSalt());
            while (await reader.WaitToReadAsync())
            {
                while (reader.TryRead(out var entry))
                {
                    try
                    {
                        entry.HmacSignature = ComputeHmac(entry, hmacKey);
                        string json = JsonSerializer.Serialize(entry);

                        lock (LogLock)
                        {
                            string logFilePath = GetLogFilePath(entry.Timestamp);
                            bool isNewFile = !File.Exists(logFilePath);
                            File.AppendAllText(logFilePath, json + Environment.NewLine);
                            if (isNewFile)
                            {
                                ApplyFileAcl(logFilePath);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to write audit log: {ex.Message}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Audit log queue processing crashed: {ex.Message}");
        }
    }

    private static string GetLogFilePath(DateTime timestamp)
    {
        string baseName = $"audit_{timestamp:yyyy-MM-dd}";
        string candidate = Path.Combine(LogsDirectory, $"{baseName}.log");
        if (!File.Exists(candidate) || new FileInfo(candidate).Length < _maxFileSizeBytes)
        {
            return candidate;
        }

        int index = 1;
        while (true)
        {
            candidate = Path.Combine(LogsDirectory, $"{baseName}_{index}.log");
            if (!File.Exists(candidate) || new FileInfo(candidate).Length < _maxFileSizeBytes)
            {
                return candidate;
            }
            index++;
        }
    }

    private static void CleanupOldLogs()
    {
        try
        {
            if (!Directory.Exists(LogsDirectory))
            {
                return;
            }

            var cutoff = DateTime.UtcNow.AddDays(-_retentionDays);
            var files = new DirectoryInfo(LogsDirectory)
                .GetFiles("audit_*.log")
                .OrderBy(f => f.LastWriteTimeUtc)
                .ToList();

            long totalSize = 0;
            var remaining = new List<FileInfo>();

            foreach (var file in files)
            {
                if (file.LastWriteTimeUtc < cutoff)
                {
                    try { file.Delete(); } catch { /* best effort */ }
                }
                else
                {
                    totalSize += file.Length;
                    remaining.Add(file);
                }
            }

            foreach (var file in remaining)
            {
                if (totalSize <= _maxTotalDirectorySizeBytes)
                {
                    break;
                }

                long len = file.Length;
                try
                {
                    file.Delete();
                    totalSize -= len;
                }
                catch { /* best effort */ }
            }
        }
        catch
        {
            // Best effort cleanup
        }
    }

    private static string GetCurrentUserSid()
    {
        try
        {
            var identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value ?? "Unknown";
        }
        catch
        {
            return "Unknown";
        }
    }

    private static void ApplyDirectoryAcl(string directoryPath)
    {
        try
        {
            var directoryInfo = new DirectoryInfo(directoryPath);
            var security = directoryInfo.GetAccessControl();
            security.SetAccessRuleProtection(true, false);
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
            System.Diagnostics.Debug.WriteLine($"Failed to secure logs directory: {ex.Message}");
        }
    }

    private static void ApplyFileAcl(string filePath)
    {
        try
        {
            var fileInfo = new FileInfo(filePath);
            var security = fileInfo.GetAccessControl();
            security.SetAccessRuleProtection(true, false);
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
            System.Diagnostics.Debug.WriteLine($"Failed to secure log file: {ex.Message}");
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Audit Log Entry Model
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Represents an immutable security audit event with cryptographic HMAC signature.
    /// </summary>
    public sealed class AuditLogEntry
    {
        /// <summary>
        /// Gets or sets the UTC timestamp of the audit event.
        /// </summary>
        public DateTime Timestamp { get; set; }

        /// <summary>
        /// Gets or sets the event type identifier.
        /// </summary>
        public string EventType { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the target credential identifier if applicable.
        /// </summary>
        public Guid? CredentialId { get; set; }

        /// <summary>
        /// Gets or sets the target credential name if applicable.
        /// </summary>
        public string? CredentialName { get; set; }

        /// <summary>
        /// Gets or sets the action performed.
        /// </summary>
        public string? Action { get; set; }

        /// <summary>
        /// Gets or sets the protocol involved.
        /// </summary>
        public string? Protocol { get; set; }

        /// <summary>
        /// Gets or sets the target remote hostname.
        /// </summary>
        public string? Hostname { get; set; }

        /// <summary>
        /// Gets or sets whether the action was successful.
        /// </summary>
        public bool? Success { get; set; }

        /// <summary>
        /// Gets or sets the Windows User SID that performed the action.
        /// </summary>
        public string UserSid { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the Windows machine name.
        /// </summary>
        public string MachineName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the base64-encoded HMAC-SHA256 signature for payload integrity.
        /// </summary>
        public string HmacSignature { get; set; } = string.Empty;
    }
}
