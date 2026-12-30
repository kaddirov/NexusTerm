using System.Windows.Input;
using System.IO;
using System.Threading.Tasks;
using System;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;
using NexusTerm.Presentation.Core;
using NexusTerm.Presentation.Services;

namespace NexusTerm.Presentation.ViewModels;

public class KeyboardShortcutItem : ViewModelBase
{
    private string _actionId = string.Empty;
    public string ActionId
    {
        get => _actionId;
        set
        {
            if (SetProperty(ref _actionId, value))
            {
                OnPropertyChanged(nameof(DisplayName));
            }
        }
    }

    public string DisplayName => FormatActionName(ActionId);

    private string _gesture = string.Empty;
    public string Gesture
    {
        get => _gesture;
        set
        {
            if (SetProperty(ref _gesture, value))
            {
                OnPropertyChanged(nameof(KeyParts));
            }
        }
    }

    public IReadOnlyList<string> KeyParts => FormatKeyParts(Gesture);

    private static string FormatActionName(string actionId) => actionId switch
    {
        "Tab.Next" => "Onglet suivant",
        "Tab.Previous" => "Onglet précédent",
        "Tab.Close" => "Fermer l'onglet",
        "Session.Reconnect" => "Reconnecter la session",
        "Session.CloseDisconnected" => "Fermer les déconnectées",
        "Terminal.Search" => "Rechercher",
        "CommandPalette.Open" => "Palette de commandes",
        "Settings.Open" => "Paramètres",
        _ => actionId
    };

    public static IReadOnlyList<string> FormatKeyParts(string? gesture)
    {
        if (string.IsNullOrWhiteSpace(gesture))
        {
            return Array.Empty<string>();
        }

        return gesture
            .Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => part switch
            {
                "OemComma" => ",",
                "OemPeriod" => ".",
                "OemPlus" => "+",
                "OemMinus" => "-",
                "Return" => "Enter",
                "Escape" => "Esc",
                "Left" => "←",
                "Right" => "→",
                "Up" => "↑",
                "Down" => "↓",
                "Control" => "Ctrl",
                _ => part
            })
            .ToArray();
    }
}

public class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsRepository _settingsRepository;
    private readonly IConfigurationBackupService _backupService;
    private readonly IToastService _toastService;
    private readonly IEventAggregator _eventAggregator;
    private readonly ISessionRepository _sessionRepository;
    private readonly IDialogService _dialogService;
    private readonly ILocalizationService _localizationService;
    private readonly ICredentialRepository? _credentialRepository;
    private readonly AppSettings _settings;

    public SettingsViewModel(ISettingsRepository settingsRepository,
        IConfigurationBackupService backupService,
        IToastService toastService,
        IEventAggregator eventAggregator,
        ISessionRepository sessionRepository,
        IDialogService dialogService,
        ILocalizationService localizationService,
        ICredentialRepository? credentialRepository = null)
    {
        _settingsRepository = settingsRepository;
        _backupService = backupService;
        _toastService = toastService;
        _eventAggregator = eventAggregator;
        _sessionRepository = sessionRepository;
        _dialogService = dialogService;
        _localizationService = localizationService;
        _credentialRepository = credentialRepository;
        _settings = _settingsRepository.LoadSettings();

        // Initialize properties from loaded settings
        SelectedTheme = _settings.Theme;
        SelectedLanguage = _settings.Language;
        string loadedFont = _settings.Ssh.FontFamily ?? "Consolas";
        SshFontFamily = AvailableFontFamilies.Find(f => loadedFont.Contains(f, StringComparison.OrdinalIgnoreCase))
            ?? loadedFont.Split(',')[0].Trim();
        SshFontSize = _settings.Ssh.FontSize;
        SshBackgroundColor = _settings.Ssh.BackgroundColor;
        SshForegroundColor = _settings.Ssh.ForegroundColor;
        SshAnsiGreen = string.IsNullOrWhiteSpace(_settings.Ssh.AnsiGreen) ? "#7EE787" : _settings.Ssh.AnsiGreen;
        SshAnsiBlue = string.IsNullOrWhiteSpace(_settings.Ssh.AnsiBlue) ? "#58A6FF" : _settings.Ssh.AnsiBlue;
        SshAnsiRed = string.IsNullOrWhiteSpace(_settings.Ssh.AnsiRed) ? "#FF7B72" : _settings.Ssh.AnsiRed;
        SshAnsiYellow = string.IsNullOrWhiteSpace(_settings.Ssh.AnsiYellow) ? "#F2CC60" : _settings.Ssh.AnsiYellow;
        SshAnsiCyan = string.IsNullOrWhiteSpace(_settings.Ssh.AnsiCyan) ? "#79C0FF" : _settings.Ssh.AnsiCyan;
        ConnectionTimeout = _settings.ConnectionTimeout;
        InactivityTimeout = _settings.InactivityTimeout;
        ConfirmTabClose = _settings.ConfirmTabClose;
        AutoReconnectEnabled = _settings.AutoReconnectEnabled;
        AutoReconnectMaxAttempts = _settings.AutoReconnectMaxAttempts;
        AutoReconnectInitialDelaySeconds = _settings.AutoReconnectInitialDelaySeconds;
        KeyboardShortcuts = new System.Collections.ObjectModel.ObservableCollection<KeyboardShortcutItem>(
            AppSettings.GetDefaultKeyboardShortcuts().Select(kvp => new KeyboardShortcutItem
            {
                ActionId = kvp.Key,
                Gesture = _settings.KeyboardShortcuts != null && _settings.KeyboardShortcuts.TryGetValue(kvp.Key, out var custom) && !string.IsNullOrWhiteSpace(custom)
                    ? custom
                    : kvp.Value
            }));
        ResetShortcutsCommand = new RelayCommand(() =>
        {
            KeyboardShortcuts.Clear();
            foreach (var kvp in AppSettings.GetDefaultKeyboardShortcuts())
            {
                KeyboardShortcuts.Add(new KeyboardShortcutItem { ActionId = kvp.Key, Gesture = kvp.Value });
            }
        });
        CheckForUpdatesOnStartup = _settings.CheckForUpdatesOnStartup;
        LogRetentionDays = _settings.LogRetentionDays;
        AuditLogMaxFileSizeMb = _settings.AuditLogMaxFileSizeMb;
        AuditLogMaxTotalSizeMb = _settings.AuditLogMaxTotalSizeMb;
        CrashLogMaxTotalSizeMb = _settings.CrashLogMaxTotalSizeMb;
        SessionLogDirectory = string.IsNullOrWhiteSpace(_settings.SessionLogDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "LOGS")
            : _settings.SessionLogDirectory;
        DefaultSftpDownloadDirectory = string.IsNullOrWhiteSpace(_settings.DefaultSftpDownloadDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "DOWNLOAD")
            : _settings.DefaultSftpDownloadDirectory;
        EnableKeywordHighlighting = _settings.EnableKeywordHighlighting;
        HighlightRules = new System.Collections.ObjectModel.ObservableCollection<KeywordHighlightRule>(
            (_settings.KeywordHighlightRules ?? AppSettings.GetDefaultHighlightRules()).Select(r => new KeywordHighlightRule
            {
                IsEnabled = r.IsEnabled,
                Name = r.Name,
                Pattern = r.Pattern,
                ColorHex = r.ColorHex,
                IgnoreCase = r.IgnoreCase
            }));
        HighlightRules.CollectionChanged += (_, _) => NotifyHighlightPreviewChanged();
        DefaultUseLegacyAlgorithms = _settings.Ssh.DefaultUseLegacyAlgorithms;
        DefaultStrictHostKeyChecking = _settings.Ssh.DefaultStrictHostKeyChecking;
        EnableAntiIdle = _settings.Ssh.EnableAntiIdle;
        AntiIdleIntervalSeconds = _settings.Ssh.AntiIdleIntervalSeconds > 0 ? _settings.Ssh.AntiIdleIntervalSeconds : 60;
        Scrollback = _settings.Ssh.Scrollback > 0 ? _settings.Ssh.Scrollback : 20000;

        // Initialize RDP settings
        if (_settings.Rdp == null)
        {
            _settings.Rdp = new();
        }

        RdpUseLegacyMode = _settings.Rdp.UseLegacyMode;
        RdpRedirectDrives = _settings.Rdp.RedirectDrives;
        RdpRedirectPrinters = _settings.Rdp.RedirectPrinters;
        RdpRedirectClipboard = _settings.Rdp.RedirectClipboard;
        RdpSmartSizing = _settings.Rdp.SmartSizing;
        RdpAdminMode = _settings.Rdp.AdminMode;
        RdpEnableNla = _settings.Rdp.EnableNla;
        RdpDynamicResolution = _settings.Rdp.DynamicResolution;
        RdpIgnoreCertErrors = _settings.Rdp.IgnoreCertErrors;

        SaveCommand = new RelayCommand(SaveAndClose);
        CancelCommand = new RelayCommand(Cancel);
        PickColorCommand = new RelayCommand(PickColor);
        ResetSshColorsCommand = new RelayCommand(ResetSshColors);
        ExportCommand = new AsyncRelayCommand(ExportAsync);
        ImportCommand = new AsyncRelayCommand(ImportAsync);
        PerformResetCommand = new AsyncRelayCommand(PerformResetAsync);
        OpenSessionLogsFolderCommand = new RelayCommand(OpenSessionLogsFolder);
        BrowseSessionLogDirectoryCommand = new RelayCommand(BrowseSessionLogDirectory);
        BrowseDefaultSftpDownloadDirectoryCommand = new RelayCommand(BrowseDefaultSftpDownloadDirectory);
        AddHighlightRuleCommand = new RelayCommand(() => HighlightRules.Add(new KeywordHighlightRule
        {
            IsEnabled = true,
            Name = "Nouvelle règle",
            Pattern = "",
            ColorHex = "#e879f9",
            IgnoreCase = true
        }));
        RemoveHighlightRuleCommand = new RelayCommand(p =>
        {
            if (p is KeywordHighlightRule rule)
            {
                HighlightRules.Remove(rule);
            }
        });
        ResetHighlightRulesCommand = new RelayCommand(() =>
        {
            HighlightRules.Clear();
            foreach (var r in AppSettings.GetDefaultHighlightRules())
            {
                HighlightRules.Add(r);
            }
        });
    }

    public Action? CloseAction { get; set; }

    // Theme Settings
    public List<string> AvailableThemes { get; } = new() { "Oceanic Deep", "Modern Clean Light", "Solarized", "Nord", "GitHub Light", "Mint Light", "Lavender Light", "Sable / Parchemin", "Polaire / Glacier", "Matcha / Thé Vert", "Sable Rose / Champagne" };

    // Language Settings
    public IReadOnlyList<LanguageOption> AvailableLanguages => LocalizationManager.AvailableLanguages;

    private string _selectedLanguage = "fr";
    public string SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (SetProperty(ref _selectedLanguage, value))
            {
                _localizationService.ApplyLanguage(value);
            }
        }
    }

    private string _selectedTheme = "Mint Light";
    public string SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (SetProperty(ref _selectedTheme, value))
            {
                // Live preview the theme directly when dropdown changes
                NexusTerm.Presentation.Services.ThemeManager.ApplyTheme(value);
            }
        }
    }

    public record FontSizeOption(int Value, string Label);
    public record ScrollbackOption(int Value, string Label);

    public List<string> AvailableFontFamilies { get; } = LoadInstalledMonospaceFonts();

    private static List<string> LoadInstalledMonospaceFonts()
    {
        string[] candidates =
        {
            "Consolas",
            "Cascadia Mono",
            "Cascadia Code",
            "Courier New",
            "Lucida Console",
            "JetBrains Mono",
            "Fira Code",
            "Source Code Pro",
            "Hack",
            "DejaVu Sans Mono",
            "Ubuntu Mono"
        };

        var installed = System.Windows.Media.Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var result = candidates.Where(c => installed.Contains(c)).ToList();
        return result.Count > 0 ? result : new List<string> { "Consolas", "Courier New", "Lucida Console" };
    }

    public List<FontSizeOption> AvailableFontSizes { get; } = new()
    {
        new(12, "Petite (12px)"),
        new(14, "Moyenne (14px)"),
        new(16, "Grande (16px)"),
        new(18, "Très Grande (18px)"),
        new(20, "Énorme (20px)")
    };

    public List<ScrollbackOption> AvailableScrollbacks { get; } = new()
    {
        new(1000, "1 000 lignes"),
        new(5000, "5 000 lignes"),
        new(10000, "10 000 lignes"),
        new(20000, "20 000 lignes"),
        new(50000, "50 000 lignes")
    };

    // SSH Settings Properties
    private string _sshFontFamily = "Consolas";
    public string SshFontFamily
    {
        get => _sshFontFamily;
        set => SetProperty(ref _sshFontFamily, value);
    }

    private int _sshFontSize = 14;
    public int SshFontSize
    {
        get => _sshFontSize;
        set => SetProperty(ref _sshFontSize, value);
    }

    private string _sshBackgroundColor = "#0D1117";
    public string SshBackgroundColor
    {
        get => _sshBackgroundColor;
        set => SetProperty(ref _sshBackgroundColor, value);
    }

    private string _sshForegroundColor = "#C9D1D9";
    public string SshForegroundColor
    {
        get => _sshForegroundColor;
        set => SetProperty(ref _sshForegroundColor, value);
    }

    private string _sshAnsiGreen = "#7EE787";
    public string SshAnsiGreen
    {
        get => _sshAnsiGreen;
        set => SetProperty(ref _sshAnsiGreen, value);
    }

    private string _sshAnsiBlue = "#58A6FF";
    public string SshAnsiBlue
    {
        get => _sshAnsiBlue;
        set => SetProperty(ref _sshAnsiBlue, value);
    }

    private string _sshAnsiRed = "#FF7B72";
    public string SshAnsiRed
    {
        get => _sshAnsiRed;
        set => SetProperty(ref _sshAnsiRed, value);
    }

    private string _sshAnsiYellow = "#F2CC60";
    public string SshAnsiYellow
    {
        get => _sshAnsiYellow;
        set => SetProperty(ref _sshAnsiYellow, value);
    }

    private string _sshAnsiCyan = "#79C0FF";
    public string SshAnsiCyan
    {
        get => _sshAnsiCyan;
        set => SetProperty(ref _sshAnsiCyan, value);
    }

    private int _connectionTimeout;
    public int ConnectionTimeout
    {
        get => _connectionTimeout;
        set => SetProperty(ref _connectionTimeout, value);
    }

    private int _scrollback;
    public int Scrollback
    {
        get => _scrollback;
        set => SetProperty(ref _scrollback, value);
    }

    private int _inactivityTimeout;
    /// <summary>
    /// Gets or sets the inactivity timeout in minutes.
    /// </summary>
    public int InactivityTimeout
    {
        get => _inactivityTimeout;
        set => SetProperty(ref _inactivityTimeout, value);
    }

    private bool _confirmTabClose;
    public bool ConfirmTabClose
    {
        get => _confirmTabClose;
        set => SetProperty(ref _confirmTabClose, value);
    }

    private bool _autoReconnectEnabled = true;
    public bool AutoReconnectEnabled
    {
        get => _autoReconnectEnabled;
        set => SetProperty(ref _autoReconnectEnabled, value);
    }

    private int _autoReconnectMaxAttempts = 5;
    public int AutoReconnectMaxAttempts
    {
        get => _autoReconnectMaxAttempts;
        set => SetProperty(ref _autoReconnectMaxAttempts, value);
    }

    private int _autoReconnectInitialDelaySeconds = 3;
    public int AutoReconnectInitialDelaySeconds
    {
        get => _autoReconnectInitialDelaySeconds;
        set => SetProperty(ref _autoReconnectInitialDelaySeconds, value);
    }

    public System.Collections.ObjectModel.ObservableCollection<KeyboardShortcutItem> KeyboardShortcuts { get; }
    public ICommand ResetShortcutsCommand { get; }

    private bool _checkForUpdatesOnStartup;
    public bool CheckForUpdatesOnStartup
    {
        get => _checkForUpdatesOnStartup;
        set => SetProperty(ref _checkForUpdatesOnStartup, value);
    }

    private int _logRetentionDays;
    public int LogRetentionDays
    {
        get => _logRetentionDays;
        set => SetProperty(ref _logRetentionDays, value);
    }

    private int _auditLogMaxFileSizeMb;
    public int AuditLogMaxFileSizeMb
    {
        get => _auditLogMaxFileSizeMb;
        set => SetProperty(ref _auditLogMaxFileSizeMb, value);
    }

    private int _auditLogMaxTotalSizeMb;
    public int AuditLogMaxTotalSizeMb
    {
        get => _auditLogMaxTotalSizeMb;
        set => SetProperty(ref _auditLogMaxTotalSizeMb, value);
    }

    private int _crashLogMaxTotalSizeMb;
    public int CrashLogMaxTotalSizeMb
    {
        get => _crashLogMaxTotalSizeMb;
        set => SetProperty(ref _crashLogMaxTotalSizeMb, value);
    }

    private string _sessionLogDirectory = string.Empty;
    public string SessionLogDirectory
    {
        get => _sessionLogDirectory;
        set => SetProperty(ref _sessionLogDirectory, value);
    }

    private string _defaultSftpDownloadDirectory = string.Empty;
    public string DefaultSftpDownloadDirectory
    {
        get => _defaultSftpDownloadDirectory;
        set => SetProperty(ref _defaultSftpDownloadDirectory, value);
    }

    private bool _enableKeywordHighlighting = true;
    public bool EnableKeywordHighlighting
    {
        get => _enableKeywordHighlighting;
        set
        {
            if (SetProperty(ref _enableKeywordHighlighting, value))
            {
                NotifyHighlightPreviewChanged();
            }
        }
    }

    public System.Collections.ObjectModel.ObservableCollection<KeywordHighlightRule> HighlightRules { get; private set; } = new();

    public IReadOnlyList<string> HighlightColorPresets { get; } = new[]
    {
        "#f87171", "#fb923c", "#fbbf24", "#facc15",
        "#a3e635", "#4ade80", "#34d399", "#22d3ee",
        "#38bdf8", "#60a5fa", "#818cf8", "#a78bfa",
        "#c084fc", "#e879f9", "#f472b6", "#cbd5e1"
    };

    private int _highlightPreviewVersion;
    public int HighlightPreviewVersion
    {
        get => _highlightPreviewVersion;
        private set => SetProperty(ref _highlightPreviewVersion, value);
    }

    public void NotifyHighlightPreviewChanged() => HighlightPreviewVersion++;

    public void ApplyHighlightColor(KeywordHighlightRule rule, string colorHex)
    {
        if (rule == null || string.IsNullOrWhiteSpace(colorHex))
        {
            return;
        }

        rule.ColorHex = colorHex.Trim();
        NotifyHighlightPreviewChanged();
    }

    private bool _defaultUseLegacyAlgorithms;
    public bool DefaultUseLegacyAlgorithms
    {
        get => _defaultUseLegacyAlgorithms;
        set => SetProperty(ref _defaultUseLegacyAlgorithms, value);
    }

    private bool _defaultStrictHostKeyChecking;
    public bool DefaultStrictHostKeyChecking
    {
        get => _defaultStrictHostKeyChecking;
        set => SetProperty(ref _defaultStrictHostKeyChecking, value);
    }

    private bool _enableAntiIdle = true;
    public bool EnableAntiIdle
    {
        get => _enableAntiIdle;
        set => SetProperty(ref _enableAntiIdle, value);
    }

    private int _antiIdleIntervalSeconds = 60;
    public int AntiIdleIntervalSeconds
    {
        get => _antiIdleIntervalSeconds;
        set => SetProperty(ref _antiIdleIntervalSeconds, value);
    }

    // RDP Settings Properties
    private bool _rdpUseLegacyMode;
    public bool RdpUseLegacyMode
    {
        get => _rdpUseLegacyMode;
        set => SetProperty(ref _rdpUseLegacyMode, value);
    }

    private bool _rdpRedirectDrives;
    public bool RdpRedirectDrives
    {
        get => _rdpRedirectDrives;
        set => SetProperty(ref _rdpRedirectDrives, value);
    }

    private bool _rdpRedirectPrinters;
    public bool RdpRedirectPrinters
    {
        get => _rdpRedirectPrinters;
        set => SetProperty(ref _rdpRedirectPrinters, value);
    }

    private bool _rdpRedirectClipboard;
    public bool RdpRedirectClipboard
    {
        get => _rdpRedirectClipboard;
        set => SetProperty(ref _rdpRedirectClipboard, value);
    }

    private bool _rdpSmartSizing;
    public bool RdpSmartSizing
    {
        get => _rdpSmartSizing;
        set => SetProperty(ref _rdpSmartSizing, value);
    }

    private bool _rdpAdminMode;
    public bool RdpAdminMode
    {
        get => _rdpAdminMode;
        set => SetProperty(ref _rdpAdminMode, value);
    }

    private bool _rdpEnableNla;
    public bool RdpEnableNla
    {
        get => _rdpEnableNla;
        set => SetProperty(ref _rdpEnableNla, value);
    }

    private bool _rdpDynamicResolution;
    public bool RdpDynamicResolution
    {
        get => _rdpDynamicResolution;
        set => SetProperty(ref _rdpDynamicResolution, value);
    }

    private bool _rdpIgnoreCertErrors;
    public bool RdpIgnoreCertErrors
    {
        get => _rdpIgnoreCertErrors;
        set => SetProperty(ref _rdpIgnoreCertErrors, value);
    }

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand PickColorCommand { get; }
    public ICommand ResetSshColorsCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand PerformResetCommand { get; }
    public ICommand OpenSessionLogsFolderCommand { get; }
    public ICommand BrowseSessionLogDirectoryCommand { get; }
    public ICommand BrowseDefaultSftpDownloadDirectoryCommand { get; }
    public ICommand AddHighlightRuleCommand { get; }
    public ICommand RemoveHighlightRuleCommand { get; }
    public ICommand ResetHighlightRulesCommand { get; }

    // Reset Properties
    private bool _resetSessions;
    public bool ResetSessions
    {
        get => _resetSessions;
        set
        {
            if (SetProperty(ref _resetSessions, value))
            {
                if (value)
                {
                    ResetFoldersOnly = false;
                }
            }
        }
    }

    private bool _resetFoldersOnly;
    public bool ResetFoldersOnly
    {
        get => _resetFoldersOnly;
        set
        {
            if (SetProperty(ref _resetFoldersOnly, value))
            {
                if (value)
                {
                    ResetSessions = false;
                }
            }
        }
    }

    private bool _resetCredentials;
    public bool ResetCredentials
    {
        get => _resetCredentials;
        set => SetProperty(ref _resetCredentials, value);
    }

    private bool _resetSettings;
    public bool ResetSettings
    {
        get => _resetSettings;
        set => SetProperty(ref _resetSettings, value);
    }

    private bool _resetSshHosts;
    public bool ResetSshHosts
    {
        get => _resetSshHosts;
        set => SetProperty(ref _resetSshHosts, value);
    }

    private bool _resetLogs;
    public bool ResetLogs
    {
        get => _resetLogs;
        set => SetProperty(ref _resetLogs, value);
    }



    private void OpenSessionLogsFolder()
    {
        try
        {
            string dir = string.IsNullOrWhiteSpace(SessionLogDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "LOGS")
                : SessionLogDirectory.Trim();
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _toastService.Error(ex.Message);
        }
    }

    private void BrowseDefaultSftpDownloadDirectory()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Dossier de téléchargement SFTP par défaut",
            InitialDirectory = !string.IsNullOrWhiteSpace(DefaultSftpDownloadDirectory) && Directory.Exists(DefaultSftpDownloadDirectory)
                ? DefaultSftpDownloadDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };

        if (dialog.ShowDialog() == true)
        {
            DefaultSftpDownloadDirectory = dialog.FolderName;
        }
    }

    private void BrowseSessionLogDirectory()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Session Logs Folder",
            InitialDirectory = !string.IsNullOrWhiteSpace(SessionLogDirectory) && Directory.Exists(SessionLogDirectory)
                ? SessionLogDirectory
                : NexusTerm.Domain.Common.AppDataPaths.BaseDataDirectory
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            SessionLogDirectory = dialog.FolderName;
        }
    }

    private void PickColor(Object? parameter)
    {
        string colorType = parameter?.ToString()?.ToLowerInvariant() ?? "background";
        string currentHex = colorType switch
        {
            "foreground" => SshForegroundColor,
            "ansigreen" => SshAnsiGreen,
            "ansiblue" => SshAnsiBlue,
            "ansired" => SshAnsiRed,
            "ansiyellow" => SshAnsiYellow,
            "ansicyan" => SshAnsiCyan,
            _ => SshBackgroundColor
        };

        using var dialog = new System.Windows.Forms.ColorDialog();
        dialog.FullOpen = true;

        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(currentHex);
            dialog.Color = System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to parse hex color '{currentHex}': {ex.Message}");
        }

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            string newHex = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
            switch (colorType)
            {
                case "foreground":
                    SshForegroundColor = newHex;
                    break;
                case "ansigreen":
                    SshAnsiGreen = newHex;
                    break;
                case "ansiblue":
                    SshAnsiBlue = newHex;
                    break;
                case "ansired":
                    SshAnsiRed = newHex;
                    break;
                case "ansiyellow":
                    SshAnsiYellow = newHex;
                    break;
                case "ansicyan":
                    SshAnsiCyan = newHex;
                    break;
                default:
                    SshBackgroundColor = newHex;
                    break;
            }
        }
    }

    /// <summary>
    /// Resets all SSH terminal colors to their default values (Nexus Dark / GitHub Terminal palette).
    /// </summary>
    private void ResetSshColors()
    {
        var defaults = new SshSettings();
        SshBackgroundColor = defaults.BackgroundColor;
        SshForegroundColor = defaults.ForegroundColor;
        SshAnsiGreen = defaults.AnsiGreen;
        SshAnsiBlue = defaults.AnsiBlue;
        SshAnsiRed = defaults.AnsiRed;
        SshAnsiYellow = defaults.AnsiYellow;
        SshAnsiCyan = defaults.AnsiCyan;
    }

    private void SaveAndClose()
    {
        // Update model
        _settings.Theme = SelectedTheme;
        _settings.Language = SelectedLanguage;
        _settings.Ssh.FontFamily = SshFontFamily;
        _settings.Ssh.FontSize = SshFontSize;
        _settings.Ssh.BackgroundColor = SshBackgroundColor;
        _settings.Ssh.ForegroundColor = SshForegroundColor;
        _settings.Ssh.AnsiGreen = SshAnsiGreen;
        _settings.Ssh.AnsiBlue = SshAnsiBlue;
        _settings.Ssh.AnsiRed = SshAnsiRed;
        _settings.Ssh.AnsiYellow = SshAnsiYellow;
        _settings.Ssh.AnsiCyan = SshAnsiCyan;
        _settings.Ssh.Scrollback = Scrollback;
        _settings.ConnectionTimeout = ConnectionTimeout;
        _settings.InactivityTimeout = InactivityTimeout;
        _settings.ConfirmTabClose = ConfirmTabClose;
        _settings.AutoReconnectEnabled = AutoReconnectEnabled;
        _settings.AutoReconnectMaxAttempts = Math.Clamp(AutoReconnectMaxAttempts, 1, 20);
        _settings.AutoReconnectInitialDelaySeconds = Math.Clamp(AutoReconnectInitialDelaySeconds, 1, 60);
        _settings.KeyboardShortcuts = KeyboardShortcuts
            .Where(s => !string.IsNullOrWhiteSpace(s.ActionId) && !string.IsNullOrWhiteSpace(s.Gesture))
            .ToDictionary(s => s.ActionId, s => s.Gesture.Trim());
        _settings.CheckForUpdatesOnStartup = CheckForUpdatesOnStartup;
        _settings.LogRetentionDays = LogRetentionDays;
        _settings.AuditLogMaxFileSizeMb = AuditLogMaxFileSizeMb;
        _settings.AuditLogMaxTotalSizeMb = AuditLogMaxTotalSizeMb;
        _settings.CrashLogMaxTotalSizeMb = CrashLogMaxTotalSizeMb;
        _settings.SessionLogDirectory = SessionLogDirectory?.Trim() ?? string.Empty;
        _settings.DefaultSftpDownloadDirectory = DefaultSftpDownloadDirectory?.Trim() ?? string.Empty;
        _settings.EnableKeywordHighlighting = EnableKeywordHighlighting;
        _settings.KeywordHighlightRules = HighlightRules
            .Where(r => !string.IsNullOrWhiteSpace(r.Pattern))
            .Select(r => new KeywordHighlightRule
            {
                IsEnabled = r.IsEnabled,
                Name = r.Name?.Trim() ?? string.Empty,
                Pattern = r.Pattern.Trim(),
                ColorHex = string.IsNullOrWhiteSpace(r.ColorHex) ? "#22d3ee" : r.ColorHex.Trim(),
                IgnoreCase = r.IgnoreCase
            })
            .ToList();

        _settings.Ssh.DefaultUseLegacyAlgorithms = DefaultUseLegacyAlgorithms;
        _settings.Ssh.DefaultStrictHostKeyChecking = DefaultStrictHostKeyChecking;
        _settings.Ssh.EnableAntiIdle = EnableAntiIdle;
        _settings.Ssh.AntiIdleIntervalSeconds = AntiIdleIntervalSeconds;

        if (_settings.Rdp == null)
        {
            _settings.Rdp = new();
        }

        _settings.Rdp.UseLegacyMode = RdpUseLegacyMode;
        _settings.Rdp.RedirectDrives = RdpRedirectDrives;
        _settings.Rdp.RedirectPrinters = RdpRedirectPrinters;
        _settings.Rdp.RedirectClipboard = RdpRedirectClipboard;
        _settings.Rdp.SmartSizing = RdpSmartSizing;
        _settings.Rdp.AdminMode = RdpAdminMode;
        _settings.Rdp.EnableNla = RdpEnableNla;
        _settings.Rdp.DynamicResolution = RdpDynamicResolution;
        _settings.Rdp.IgnoreCertErrors = RdpIgnoreCertErrors;

        // Reject invalid user input before persisting — the dialog stays open
        // so the user can correct the offending field.
        try
        {
            _settings.Validate();
        }
        catch (NexusTerm.Domain.Exceptions.DomainValidationException ex)
        {
            _toastService.Error(ex.Message, _localizationService.GetString("Common_Warning", "Paramètres invalides"));
            return;
        }

        NexusTerm.Infrastructure.Logging.SecureAuditLogger.ConfigureRetention(
            LogRetentionDays, AuditLogMaxFileSizeMb, AuditLogMaxTotalSizeMb);
        NexusTerm.Infrastructure.Logging.CrashLogger.ConfigureRetention(
            LogRetentionDays, CrashLogMaxTotalSizeMb);

        _settingsRepository.SaveSettings(_settings);
        _eventAggregator.Publish(new AppSettingsChangedMessage(_settings));

        CloseAction?.Invoke();
    }

    private void Cancel()
    {
        // Cancel changes and revert live preview theme and language if changed
        NexusTerm.Presentation.Services.ThemeManager.ApplyTheme(_settings.Theme);
        _localizationService.ApplyLanguage(_settings.Language);
        CloseAction?.Invoke();
    }

    private async Task ExportAsync()
    {
        var vm = new BackupDialogViewModel(true, dialogService: _dialogService);
        try
        {
            if (_credentialRepository != null)
            {
                var creds = await _credentialRepository.GetAllAsync();
                foreach (var c in creds.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                {
                    vm.Credentials.Add(new SelectableCredentialItem
                    {
                        Id = c.Id,
                        Name = c.Name,
                        Username = c.Username,
                        IsSelected = true
                    });
                }
            }
        }
        catch
        {
            // Keep export functional even if credential list cannot be preloaded
        }

        _eventAggregator.Publish(new ShowBackupDialogMessage(vm));

        if (vm.DialogResult)
        {
            try
            {
                await _backupService.ExportAsync(vm.FilePath, vm.Password, vm.GetSelectedCredentialIds());
                _toastService.Success(_localizationService.GetString("Msg_ConfigExportSuccess", "Configuration exportée avec succès !"));
            }
            catch (Exception ex)
            {
                _toastService.Error(_localizationService.Format("Msg_ConfigExportFailed", ex.Message));
            }
        }
    }

    private async Task ImportAsync()
    {
        var vm = new BackupDialogViewModel(false, dialogService: _dialogService);
        _eventAggregator.Publish(new ShowBackupDialogMessage(vm));

        if (vm.DialogResult)
        {
            var title = _localizationService.GetString("Common_Warning", "Attention");
            var message = _localizationService.GetString("Msg_ImportOverwriteConfirm", "L'importation va écraser votre configuration actuelle (Sessions, Identifiants, Paramètres).\n\nSouhaitez-vous continuer ?");

            bool confirmed = await _dialogService.ShowConfirmationAsync(title, message);
            if (confirmed)
            {
                try
                {
                    await _backupService.ImportAsync(vm.FilePath, vm.Password);
                    _toastService.Success(_localizationService.GetString("Msg_ConfigImportSuccess", "Configuration importée ! Redémarrage..."));

                    await Task.Delay(1000); // Give time for toast
                    var exePath = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exePath) { UseShellExecute = true });
                    }
                    System.Windows.Application.Current.Shutdown();
                }
                catch (Exception ex)
                {
                    _toastService.Error(_localizationService.Format("Msg_ConfigImportFailed", ex.Message));
                }
            }
        }
    }

    private async Task PerformResetAsync()
    {
        if (!ResetSessions && !ResetFoldersOnly && !ResetCredentials && !ResetSettings && !ResetSshHosts && !ResetLogs)
        {
            _toastService.Error(_localizationService.GetString("Msg_SelectResetOption", "Veuillez sélectionner au moins une option à réinitialiser."));
            return;
        }

        var confirmTitle = _localizationService.GetString("Msg_ResetConfirmTitle", "Confirmer la réinitialisation");
        var confirmMsg = _localizationService.GetString("Msg_ResetConfirm", "Êtes-vous sûr de vouloir réinitialiser les éléments sélectionnés ?\n\nL'application va se fermer pour appliquer ces changements.");

        bool isConfirmed = await _dialogService.ShowConfirmationAsync(confirmTitle, confirmMsg);
        if (!isConfirmed)
        {
            return;
        }

        try
        {
            string nexusLocalFolder = NexusTerm.Domain.Common.AppDataPaths.BaseDataDirectory;

            // 1. Reset Sessions & Folders
            if (ResetSessions)
            {
                string sessionsDir = Path.Combine(nexusLocalFolder, "Sessions");
                if (Directory.Exists(sessionsDir))
                {
                    foreach (var file in Directory.GetFiles(sessionsDir, "*.sess"))
                    {
                        File.Delete(file);
                    }
                }
                string foldersFile = Path.Combine(nexusLocalFolder, "folders.json");
                if (File.Exists(foldersFile))
                {
                    File.Delete(foldersFile);
                }
            }
            // 2. Reset Folders only (Keep sessions)
            else if (ResetFoldersOnly)
            {
                string foldersFile = Path.Combine(nexusLocalFolder, "folders.json");
                if (File.Exists(foldersFile))
                {
                    File.Delete(foldersFile);
                }

                var sessions = await _sessionRepository.GetAllAsync(decryptOptions: false);
                foreach (var s in sessions)
                {
                    var updatedSession = s.WithFolderPath(string.Empty);
                    await _sessionRepository.SaveAsync(updatedSession);
                }
            }

            // 3. Reset Credentials
            if (ResetCredentials)
            {
                string credsDir = Path.Combine(nexusLocalFolder, "Credentials");
                if (Directory.Exists(credsDir))
                {
                    foreach (var file in Directory.GetFiles(credsDir, "*.cred"))
                    {
                        File.Delete(file);
                    }
                }
            }

            // 4. Reset Global Settings
            if (ResetSettings)
            {
                string settingsFile = NexusTerm.Domain.Common.AppDataPaths.SettingsFilePath;
                if (File.Exists(settingsFile))
                {
                    File.Delete(settingsFile);
                }
            }
            // 5. Reset SSH Host Keys only (if global settings aren't reset entirely)
            else if (ResetSshHosts)
            {
                var appSettings = _settingsRepository.LoadSettings();
                appSettings.Ssh.KnownHosts.Clear();
                _settingsRepository.SaveSettings(appSettings);
            }

            // 6. Reset logs / history
            if (ResetLogs)
            {
                string[] logsDirs = {
                    Path.Combine(nexusLocalFolder, "Logs"),
                    Path.Combine(nexusLocalFolder, "Audit"),
                    Path.Combine(nexusLocalFolder, "Crashes")
                };

                foreach (var dir in logsDirs)
                {
                    if (Directory.Exists(dir))
                    {
                        foreach (var file in Directory.GetFiles(dir))
                        {
                            try { File.Delete(file); } catch { /* ignore locked files */ }
                        }
                    }
                }
            }

            _toastService.Success(_localizationService.GetString("Msg_ResetSuccess", "Réinitialisation effectuée. Fermeture de l'application..."));
            await Task.Delay(1500);
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            _toastService.Error(_localizationService.Format("Msg_ResetFailed", ex.Message));
        }
    }
}
