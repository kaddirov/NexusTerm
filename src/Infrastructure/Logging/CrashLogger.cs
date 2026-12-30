// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: CrashLogger.cs
// Layer: Infrastructure
// Responsibility: Captures unhandled exceptions to disk for debugging.
// =====================================================================

using System.IO;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Security;

namespace NexusTerm.Infrastructure.Logging;

/// <summary>
/// Implementation of ICrashLogger using file system storage.
/// </summary>
public sealed class CrashLogger : ICrashLogger
{
    private static string CrashesDirectory => Path.Combine(
        NexusTerm.Domain.Common.AppDataPaths.BaseDataDirectory,
        "Crashes"
    );
    private static readonly object RuntimeLogLock = new();
    private static int _retentionDays = 30;
    private static long _maxTotalDirectorySizeBytes = 50L * 1024 * 1024; // 50 MB total

    /// <summary>
    /// Updates crash log retention and size limits at runtime and runs cleanup.
    /// </summary>
    public static void ConfigureRetention(int retentionDays, int maxTotalSizeMb)
    {
        _retentionDays = Math.Clamp(retentionDays, 1, 3650);
        _maxTotalDirectorySizeBytes = Math.Clamp(maxTotalSizeMb, 5, 10240) * 1024L * 1024L;
        CleanupOldCrashes();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CrashLogger"/> class.
    /// </summary>
    public CrashLogger()
    {
        try
        {
            if (!Directory.Exists(CrashesDirectory))
            {
                Directory.CreateDirectory(CrashesDirectory);
            }
            CleanupOldCrashes();
        }
        catch
        {
            // Best effort - if we can't create directory, logging will fail gracefully
        }
    }

    /// <inheritdoc/>
    public async Task<string?> LogCrashAsync(Exception ex, string context = "Global")
    {
        try
        {
            string safeContext = SecretRedactor.Redact(context);
            string safeFileContext = SanitizeFileNameSegment(safeContext);
            string fileName = $"crash_{DateTime.Now:yyyyMMdd_HHmmss}_{safeFileContext}.txt";
            string filePath = Path.Combine(CrashesDirectory, fileName);

            var report = new System.Text.StringBuilder();
            report.AppendLine("========================================");
            report.AppendLine("NexusTerm Crash Report");
            report.AppendLine("========================================");
            report.AppendLine($"Timestamp: {DateTime.Now:O}");
            report.AppendLine($"App Version: {System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version}");
            report.AppendLine($"OS Version: {Environment.OSVersion}");
            report.AppendLine($"Machine Name: {Environment.MachineName}");
            report.AppendLine($"Context: {safeContext}");
            report.AppendLine("----------------------------------------");
            report.AppendLine("Exception Details:");
            report.AppendLine($"Type: {ex.GetType().FullName}");
            report.AppendLine($"Message: {SecretRedactor.Redact(ex.Message)}");
            report.AppendLine("----------------------------------------");
            report.AppendLine("Stack Trace:");
            report.AppendLine(SecretRedactor.Redact(ex.StackTrace ?? string.Empty));

            if (ex.InnerException != null)
            {
                report.AppendLine("----------------------------------------");
                report.AppendLine("Inner Exception:");
                report.AppendLine($"Type: {ex.InnerException.GetType().FullName}");
                report.AppendLine($"Message: {SecretRedactor.Redact(ex.InnerException.Message)}");
                report.AppendLine(SecretRedactor.Redact(ex.InnerException.StackTrace ?? string.Empty));
            }

            // Using pure file I/O instead of async stream for safety in crash scenarios?
            // Async is fine if the process isn't corrupted beyond task scheduling.
            await File.WriteAllTextAsync(filePath, report.ToString());

            return filePath;
        }
        catch
        {
            // Swallow exceptions during crash logging to prevent recursion
            return null;
        }
    }

    /// <inheritdoc/>
    public string? LogCrash(Exception ex, string context = "Global")
    {
        try
        {
            string safeContext = SecretRedactor.Redact(context);
            string safeFileContext = SanitizeFileNameSegment(safeContext);
            string fileName = $"crash_{DateTime.Now:yyyyMMdd_HHmmss}_{safeFileContext}.txt";
            string filePath = Path.Combine(CrashesDirectory, fileName);

            var report = new System.Text.StringBuilder();
            report.AppendLine("========================================");
            report.AppendLine("NexusTerm Crash Report");
            report.AppendLine("========================================");
            report.AppendLine($"Timestamp: {DateTime.Now:O}");
            report.AppendLine($"App Version: {System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version}");
            report.AppendLine($"OS Version: {Environment.OSVersion}");
            report.AppendLine($"Machine Name: {Environment.MachineName}");
            report.AppendLine($"Context: {safeContext}");
            report.AppendLine("----------------------------------------");
            report.AppendLine("Exception Details:");
            report.AppendLine($"Type: {ex.GetType().FullName}");
            report.AppendLine($"Message: {SecretRedactor.Redact(ex.Message)}");
            report.AppendLine("----------------------------------------");
            report.AppendLine("Stack Trace:");
            report.AppendLine(SecretRedactor.Redact(ex.StackTrace ?? string.Empty));

            if (ex.InnerException != null)
            {
                report.AppendLine("----------------------------------------");
                report.AppendLine("Inner Exception:");
                report.AppendLine($"Type: {ex.InnerException.GetType().FullName}");
                report.AppendLine($"Message: {SecretRedactor.Redact(ex.InnerException.Message)}");
                report.AppendLine(SecretRedactor.Redact(ex.InnerException.StackTrace ?? string.Empty));
            }

            File.WriteAllText(filePath, report.ToString());

            return filePath;
        }
        catch
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public void LogInfo(string message, string category = "Info")
    {
        try
        {
            // Simple synchronous append for reliability
            // Use a shared runtime log file
            string runtimeLogPath = Path.Combine(CrashesDirectory, "runtime.log");
            string safeCategory = SecretRedactor.Redact(category);
            string safeMessage = SecretRedactor.Redact(message);
            string entry = $"[{DateTime.Now:HH:mm:ss.fff}] [{safeCategory}] {safeMessage}{Environment.NewLine}";

            // Fire and forget, but with locking if needed? For now, simple append.
            // File.AppendAllText is thread-safe for basic usage but multiple processes might contend.
            // We are single process mostly.
            lock (RuntimeLogLock)
            {
                File.AppendAllText(runtimeLogPath, entry);
            }
        }
        catch { /* Best effort logging */ }
    }

    private static string SanitizeFileNameSegment(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "Global";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var chars = value.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(invalidChars, chars[i]) >= 0)
            {
                chars[i] = '_';
            }
        }
        return new string(chars);
    }

    private static void CleanupOldCrashes()
    {
        try
        {
            if (!Directory.Exists(CrashesDirectory))
            {
                return;
            }

            var cutoff = DateTime.UtcNow.AddDays(-_retentionDays);
            var files = new DirectoryInfo(CrashesDirectory)
                .GetFiles("*.*")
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
}
