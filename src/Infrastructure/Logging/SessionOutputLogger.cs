using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Common;
using NexusTerm.Domain.Security;

namespace NexusTerm.Infrastructure.Logging;

/// <summary>
/// Thread-safe implementation of <see cref="ISessionOutputLogger"/> that writes UTF-8
/// terminal transcripts with ANSI/CSI/OSC escape sequences and stray control characters stripped.
/// Creates the log file lazily on the first non-whitespace content written.
/// </summary>
public sealed class SessionOutputLogger : ISessionOutputLogger
{
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();
    private static readonly Regex AnsiEscapeRegex = new(
        @"\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)|\x1B\[[0-?]*[ -/]*[@-~]|\x1B[@-Z\\-_]",
        RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(250));

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object _syncLock = new();
    private readonly StringBuilder _lineBuffer = new();
    private StreamWriter? _writer;
    private string? _currentFilePath;
    private string? _targetDirectory;
    private string? _pendingHeader;
    private bool _isRecording;
    private bool _hasWrittenContent;
    private bool _lastWasCarriageReturn;
    private bool _disposed;

    /// <summary>
    /// Gets the default directory where session transcript logs are stored.
    /// </summary>
    public static string DefaultLogsDirectory =>
        Path.Combine(AppDataPaths.BaseDataDirectory, "SessionLogs");

    /// <inheritdoc/>
    public bool IsRecording
    {
        get
        {
            lock (_syncLock)
            {
                return _isRecording;
            }
        }
    }

    /// <inheritdoc/>
    public string? CurrentFilePath
    {
        get
        {
            lock (_syncLock)
            {
                return _currentFilePath;
            }
        }
    }

    /// <inheritdoc/>
    public string Start(string sessionName, string? host = null, string? outputDirectory = null)
    {
        lock (_syncLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            StopCore();

            string targetDirectory = string.IsNullOrWhiteSpace(outputDirectory)
                ? DefaultLogsDirectory
                : outputDirectory;

            string safeName = SanitizeSegment(sessionName, "session");
            string safeHost = string.IsNullOrWhiteSpace(host) ? string.Empty : SanitizeSegment(host, string.Empty);
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);

            string fileName = string.IsNullOrEmpty(safeHost)
                ? $"{safeName}_{timestamp}.log"
                : $"{safeName}_{safeHost}_{timestamp}.log";

            string fullPath = Path.Combine(targetDirectory, fileName);

            var headerBuilder = new StringBuilder();
            headerBuilder.AppendLine("=== NexusTerm Session Log ===");
            headerBuilder.AppendLine($"Session: {SecretRedactor.Redact(sessionName)}");
            if (!string.IsNullOrWhiteSpace(host))
            {
                headerBuilder.AppendLine($"Host: {SecretRedactor.Redact(host)}");
            }
            headerBuilder.AppendLine($"Started: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
            headerBuilder.AppendLine(new string('=', 40));

            _lineBuffer.Clear();
            _lastWasCarriageReturn = false;
            _targetDirectory = targetDirectory;
            _pendingHeader = headerBuilder.ToString();
            _hasWrittenContent = false;
            _currentFilePath = fullPath;
            _isRecording = true;
            return fullPath;
        }
    }

    /// <inheritdoc/>
    public void Append(string rawData)
    {
        if (string.IsNullOrEmpty(rawData))
        {
            return;
        }

        string cleaned = SecretRedactor.Redact(StripAnsi(rawData));
        if (string.IsNullOrEmpty(cleaned))
        {
            return;
        }

        lock (_syncLock)
        {
            if (_disposed || !_isRecording)
            {
                return;
            }

            ProcessTextLocked(cleaned);
        }
    }

    /// <inheritdoc/>
    public void Stop()
    {
        lock (_syncLock)
        {
            StopCore();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_syncLock)
        {
            if (_disposed)
            {
                return;
            }

            StopCore();
            _disposed = true;
        }
    }

    private void ProcessTextLocked(string text)
    {
        foreach (char ch in text)
        {
            if (ch == '\r')
            {
                _lastWasCarriageReturn = true;
                continue;
            }

            if (ch == '\n')
            {
                FlushLineLocked();
                _lastWasCarriageReturn = false;
                continue;
            }

            if (_lastWasCarriageReturn)
            {
                // Standalone CR (not followed by LF): treat as carriage return to start of line.
                _lineBuffer.Clear();
                _lastWasCarriageReturn = false;
            }

            if (ch == '\b')
            {
                if (_lineBuffer.Length > 0)
                {
                    _lineBuffer.Length -= 1;
                }
                continue;
            }

            if (ch == '\t' || !IsControlCharToStrip(ch))
            {
                _lineBuffer.Append(ch);
            }
        }
    }

    private void FlushLineLocked()
    {
        string line = SecretRedactor.Redact(_lineBuffer.ToString());
        _lineBuffer.Clear();

        if (!_hasWrittenContent && string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        var writer = EnsureWriterLocked();
        writer.WriteLine(line);
        _hasWrittenContent = true;
    }

    private StreamWriter EnsureWriterLocked()
    {
        if (_writer is not null)
        {
            return _writer;
        }

        if (!string.IsNullOrWhiteSpace(_targetDirectory))
        {
            Directory.CreateDirectory(_targetDirectory);
        }

        var stream = new FileStream(_currentFilePath!, FileMode.Create, FileAccess.Write, FileShare.Read);
        var writer = new StreamWriter(stream, Utf8NoBom);

        if (!string.IsNullOrEmpty(_pendingHeader))
        {
            writer.Write(_pendingHeader);
            _pendingHeader = null;
        }

        _writer = writer;
        return writer;
    }

    private static bool IsControlCharToStrip(char ch) =>
        (ch <= '\x07') || ch == '\x0B' || ch == '\x0C' || (ch >= '\x0E' && ch <= '\x1F') || ch == '\x7F';

    private void StopCore()
    {
        if (!_isRecording && _writer is null)
        {
            return;
        }

        try
        {
            if (_lineBuffer.Length > 0)
            {
                string remaining = SecretRedactor.Redact(_lineBuffer.ToString());
                _lineBuffer.Clear();

                if (_hasWrittenContent || !string.IsNullOrWhiteSpace(remaining))
                {
                    var writer = EnsureWriterLocked();
                    writer.Write(remaining);
                    _hasWrittenContent = true;
                }
            }

            _writer?.Flush();
        }
        finally
        {
            _writer?.Dispose();
            _writer = null;
            _currentFilePath = null;
            _targetDirectory = null;
            _pendingHeader = null;
            _isRecording = false;
            _hasWrittenContent = false;
            _lastWasCarriageReturn = false;
        }
    }

    private static string StripAnsi(string input)
    {
        if (input.IndexOf('\x1B') < 0)
        {
            return input;
        }

        try
        {
            return AnsiEscapeRegex.Replace(input, string.Empty);
        }
        catch (RegexMatchTimeoutException)
        {
            return input;
        }
    }

    private static string SanitizeSegment(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        var builder = new StringBuilder(value.Length);
        bool lastWasUnderscore = false;

        foreach (char ch in value.Trim())
        {
            if (char.IsWhiteSpace(ch) || InvalidFileNameChars.Contains(ch))
            {
                if (!lastWasUnderscore)
                {
                    builder.Append('_');
                    lastWasUnderscore = true;
                }
            }
            else
            {
                builder.Append(ch);
                lastWasUnderscore = false;
            }
        }

        string sanitized = builder.ToString().Trim('_');
        return string.IsNullOrEmpty(sanitized) ? fallback : sanitized;
    }
}
