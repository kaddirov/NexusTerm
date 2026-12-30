
using NexusTerm.Domain.Exceptions;
using System.Text.RegularExpressions;

namespace NexusTerm.Domain.Models;
/// <summary>
/// Represents the global application settings.
/// </summary>
public class AppSettings
{
    /// <summary>
    /// Gets or sets the SSH specific settings.
    /// </summary>
    public SshSettings Ssh { get; set; } = new();

    /// <summary>
    /// Gets or sets the RDP specific settings.
    /// </summary>
    public RdpSettings Rdp { get; set; } = new();

    /// <summary>
    /// Gets or sets the global application theme.
    /// </summary>
    public string Theme { get; set; } = "Dark";

    /// <summary>
    /// Gets or sets the application language code ("fr", "en", "ar").
    /// </summary>
    public string Language { get; set; } = "fr";

    /// <summary>
    /// Gets or sets the connection timeout in seconds.
    /// </summary>
    public int ConnectionTimeout { get; set; } = 10;

    /// <summary>
    /// Gets or sets the inactivity timeout in minutes (0 = disabled).
    /// </summary>
    public int InactivityTimeout { get; set; } = 0;

    /// <summary>
    /// Gets or sets a value indicating whether to confirm before closing a session tab.
    /// </summary>
    public bool ConfirmTabClose { get; set; } = true;

    /// <summary>
    /// Gets or sets whether dropped remote sessions automatically attempt to reconnect with exponential backoff.
    /// </summary>
    public bool AutoReconnectEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the maximum number of automatic reconnection attempts (1..20).
    /// </summary>
    public int AutoReconnectMaxAttempts { get; set; } = 5;

    /// <summary>
    /// Gets or sets the initial delay in seconds before the first automatic reconnection attempt (1..60).
    /// </summary>
    public int AutoReconnectInitialDelaySeconds { get; set; } = 3;

    /// <summary>
    /// Gets or sets user-customized keyboard shortcuts (ActionId -> Gesture string, e.g. "Ctrl+Shift+P").
    /// </summary>
    public Dictionary<string, string> KeyboardShortcuts { get; set; } = GetDefaultKeyboardShortcuts();

    /// <summary>
    /// Returns the default keyboard shortcut bindings.
    /// </summary>
    public static Dictionary<string, string> GetDefaultKeyboardShortcuts() => new()
    {
        ["Tab.Next"] = "Ctrl+Tab",
        ["Tab.Previous"] = "Ctrl+Shift+Tab",
        ["Tab.Close"] = "Ctrl+W",
        ["Session.Reconnect"] = "R",
        ["Session.CloseDisconnected"] = "F",
        ["Terminal.Search"] = "Ctrl+F",
        ["CommandPalette.Open"] = "Ctrl+Shift+P",
        ["Settings.Open"] = "Ctrl+OemComma"
    };

    /// <summary>
    /// Gets or sets custom user command snippets.
    /// </summary>
    public List<CommandSnippet> UserCommands { get; set; } = new();

    /// <summary>
    /// Gets or sets the custom display order of built-in system command IDs.
    /// </summary>
    public List<string> SystemCommandOrder { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether to check for updates on startup.
    /// </summary>
    public bool CheckForUpdatesOnStartup { get; set; } = true;

    /// <summary>
    /// Gets or sets the number of days to retain audit and crash log files.
    /// </summary>
    public int LogRetentionDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets the maximum size in MB of a single audit log file before rotation.
    /// </summary>
    public int AuditLogMaxFileSizeMb { get; set; } = 10;

    /// <summary>
    /// Gets or sets the maximum total size in MB for the audit logs directory.
    /// </summary>
    public int AuditLogMaxTotalSizeMb { get; set; } = 100;

    /// <summary>
    /// Gets or sets the maximum total size in MB for the crash logs directory.
    /// </summary>
    public int CrashLogMaxTotalSizeMb { get; set; } = 50;

    /// <summary>
    /// Gets or sets the custom directory for session output logs.
    /// When empty, defaults to %LOCALAPPDATA%\NexusTerm\SessionLogs.
    /// </summary>
    public string SessionLogDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the default local directory for SFTP downloads.
    /// When empty, a Save File dialog is shown for each download.
    /// </summary>
    public string DefaultSftpDownloadDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether dynamic regex keyword highlighting is enabled in terminals.
    /// </summary>
    public bool EnableKeywordHighlighting { get; set; } = true;

    /// <summary>
    /// Gets or sets the list of regex keyword highlighting rules.
    /// </summary>
    public List<KeywordHighlightRule> KeywordHighlightRules { get; set; } = GetDefaultHighlightRules();

    /// <summary>
    /// Returns the default network/system keyword highlighting rules.
    /// </summary>
    public static List<KeywordHighlightRule> GetDefaultHighlightRules() => new()
    {
        new()
        {
            IsEnabled = true,
            Name = "Erreurs / Down",
            Pattern = @"\b(ERROR|FAIL|FAILED|DOWN|DENIED|CRITICAL|REFUSED|ERR)\b",
            ColorHex = "#f87171",
            IgnoreCase = true
        },
        new()
        {
            IsEnabled = true,
            Name = "Avertissements",
            Pattern = @"\b(WARN|WARNING|TIMEOUT|RETRY|DEGRADED)\b",
            ColorHex = "#fbbf24",
            IgnoreCase = true
        },
        new()
        {
            IsEnabled = true,
            Name = "Succès / Up",
            Pattern = @"\b(UP|OK|SUCCESS|CONNECTED|ESTABLISHED|ACTIVE|ENABLED)\b",
            ColorHex = "#4ade80",
            IgnoreCase = true
        },
        new()
        {
            IsEnabled = true,
            Name = "Adresses IPv4",
            Pattern = @"\b(?:\d{1,3}\.){3}\d{1,3}\b",
            ColorHex = "#22d3ee",
            IgnoreCase = false
        }
    };

    /// <summary>
    /// Validates all settings invariants, throwing <see cref="DomainValidationException"/>
    /// on the first violation. Intended for explicit call sites that persist user input
    /// (e.g. the settings dialog) — NOT inside repositories, where unrelated invalid
    /// fields must not block partial updates such as host-key persistence.
    /// </summary>
    /// <exception cref="DomainValidationException">Thrown when any setting is out of range.</exception>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Theme))
        {
            throw new DomainValidationException("Theme cannot be empty.");
        }

        if (ConnectionTimeout is < 1 or > 300)
        {
            throw new DomainValidationException($"Connection timeout must be between 1 and 300 seconds (got {ConnectionTimeout}).");
        }

        if (InactivityTimeout is < 0 or > 1440)
        {
            throw new DomainValidationException($"Inactivity timeout must be between 0 and 1440 minutes, 0 disables it (got {InactivityTimeout}).");
        }

        if (LogRetentionDays is < 1 or > 3650)
        {
            throw new DomainValidationException($"Log retention days must be between 1 and 3650 (got {LogRetentionDays}).");
        }

        if (AuditLogMaxFileSizeMb is < 1 or > 1024)
        {
            throw new DomainValidationException($"Audit log max file size must be between 1 and 1024 MB (got {AuditLogMaxFileSizeMb}).");
        }

        if (AuditLogMaxTotalSizeMb is < 5 or > 10240)
        {
            throw new DomainValidationException($"Audit log max total size must be between 5 and 10240 MB (got {AuditLogMaxTotalSizeMb}).");
        }

        if (CrashLogMaxTotalSizeMb is < 5 or > 10240)
        {
            throw new DomainValidationException($"Crash log max total size must be between 5 and 10240 MB (got {CrashLogMaxTotalSizeMb}).");
        }

        if (AutoReconnectMaxAttempts is < 1 or > 20)
        {
            throw new DomainValidationException($"Auto-reconnect max attempts must be between 1 and 20 (got {AutoReconnectMaxAttempts}).");
        }

        if (AutoReconnectInitialDelaySeconds is < 1 or > 60)
        {
            throw new DomainValidationException($"Auto-reconnect initial delay must be between 1 and 60 seconds (got {AutoReconnectInitialDelaySeconds}).");
        }

        Ssh.Validate();
    }
}

/// <summary>
/// Represents settings specific to the SSH terminal.
/// </summary>
public partial class SshSettings
{
    private static readonly Regex HexColorPattern =
        new(@"^#([0-9a-fA-F]{8}|[0-9a-fA-F]{6})$", RegexOptions.Compiled);

    /// <summary>
    /// Gets or sets the font family used in the SSH terminal.
    /// </summary>
    public string FontFamily { get; set; } = "Consolas, Courier New, monospace";

    /// <summary>
    /// Gets or sets the font size used in the SSH terminal.
    /// </summary>
    public int FontSize { get; set; } = 14;

    /// <summary>
    /// Gets or sets the background color of the SSH terminal (in hex format, e.g., #0D1117).
    /// </summary>
    public string BackgroundColor { get; set; } = "#0D1117"; // Dark GitHub style

    /// <summary>
    /// Gets or sets the text foreground color of the SSH terminal (in hex format, e.g., #C9D1D9).
    /// </summary>
    public string ForegroundColor { get; set; } = "#C9D1D9";

    /// <summary>
    /// Gets or sets the ANSI Green color (used for prompt user@host, success text, etc.).
    /// </summary>
    public string AnsiGreen { get; set; } = "#7EE787";

    /// <summary>
    /// Gets or sets the ANSI Blue color (used for directory paths, etc.).
    /// </summary>
    public string AnsiBlue { get; set; } = "#58A6FF";

    /// <summary>
    /// Gets or sets the ANSI Red color (used for errors, root prompt, etc.).
    /// </summary>
    public string AnsiRed { get; set; } = "#FF7B72";

    /// <summary>
    /// Gets or sets the ANSI Yellow color (used for warnings, etc.).
    /// </summary>
    public string AnsiYellow { get; set; } = "#F2CC60";

    /// <summary>
    /// Gets or sets the ANSI Cyan color.
    /// </summary>
    public string AnsiCyan { get; set; } = "#79C0FF";

    /// <summary>
    /// Gets or sets the ANSI Magenta color.
    /// </summary>
    public string AnsiMagenta { get; set; } = "#BC8CFF";

    /// <summary>
    /// Gets or sets the scrollback buffer size.
    /// </summary>
    public int Scrollback { get; set; } = 20000;

    /// <summary>
    /// Gets or sets the known host fingerprints (Host -> Fingerprint).
    /// </summary>
    public System.Collections.Generic.Dictionary<string, string> KnownHosts { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether new SSH sessions should use legacy algorithms by default.
    /// </summary>
    public bool DefaultUseLegacyAlgorithms { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether new SSH sessions should strictly check host keys by default.
    /// </summary>
    public bool DefaultStrictHostKeyChecking { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether terminal Anti-Idle is enabled by default to prevent session drops (e.g. Cisco EXEC timeout).
    /// </summary>
    public bool EnableAntiIdle { get; set; } = true;

    /// <summary>
    /// Gets or sets the interval in seconds between Anti-Idle terminal signals.
    /// </summary>
    public int AntiIdleIntervalSeconds { get; set; } = 60;

    /// <summary>
    /// Validates SSH terminal settings. See <see cref="AppSettings.Validate"/>.
    /// </summary>
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(FontFamily))
        {
            throw new DomainValidationException("SSH font family cannot be empty.");
        }

        if (FontSize is < 6 or > 72)
        {
            throw new DomainValidationException($"SSH font size must be between 6 and 72 (got {FontSize}).");
        }

        if (Scrollback is < 100 or > 1_000_000)
        {
            throw new DomainValidationException($"Scrollback buffer must be between 100 and 1,000,000 lines (got {Scrollback}).");
        }

        if (AntiIdleIntervalSeconds is < 5 or > 3600)
        {
            throw new DomainValidationException($"Anti-idle interval must be between 5 and 3600 seconds (got {AntiIdleIntervalSeconds}).");
        }

        ValidateHexColor(BackgroundColor, nameof(BackgroundColor));
        ValidateHexColor(ForegroundColor, nameof(ForegroundColor));
        if (!string.IsNullOrWhiteSpace(AnsiGreen))
        {
            ValidateHexColor(AnsiGreen, nameof(AnsiGreen));
        }

        if (!string.IsNullOrWhiteSpace(AnsiBlue))
        {
            ValidateHexColor(AnsiBlue, nameof(AnsiBlue));
        }

        if (!string.IsNullOrWhiteSpace(AnsiRed))
        {
            ValidateHexColor(AnsiRed, nameof(AnsiRed));
        }

        if (!string.IsNullOrWhiteSpace(AnsiYellow))
        {
            ValidateHexColor(AnsiYellow, nameof(AnsiYellow));
        }

        if (!string.IsNullOrWhiteSpace(AnsiCyan))
        {
            ValidateHexColor(AnsiCyan, nameof(AnsiCyan));
        }

        if (!string.IsNullOrWhiteSpace(AnsiMagenta))
        {
            ValidateHexColor(AnsiMagenta, nameof(AnsiMagenta));
        }
    }

    private static void ValidateHexColor(string value, string fieldName)
    {
        if (!HexColorPattern.IsMatch(value ?? string.Empty))
        {
            throw new DomainValidationException(
                $"{fieldName} must be an hex color like #RRGGBB or #AARRGGBB (got '{value}').");
        }
    }
}

/// <summary>
/// Represents settings specific to the RDP connection.
/// </summary>
public class RdpSettings
{
    public bool UseLegacyMode { get; set; }
    public bool RedirectDrives { get; set; }
    public bool RedirectPrinters { get; set; }
    public bool RedirectClipboard { get; set; } = true;
    public bool SmartSizing { get; set; } = true;
    public bool AdminMode { get; set; }
    public bool EnableNla { get; set; } = true;
    public bool DynamicResolution { get; set; } = true;
    public bool IgnoreCertErrors { get; set; } = true;
}
