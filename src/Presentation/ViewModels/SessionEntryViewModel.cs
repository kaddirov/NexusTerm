// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: SessionEntryViewModel.cs
// Layer: Presentation
// Responsibility: ViewModel for an active session (tab).
// =====================================================================

using System.Windows;
using System.Windows.Input;
using System.Runtime.InteropServices;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using NexusTerm.Infrastructure.Logging;
using NexusTerm.Presentation.Core;
using NexusTerm.Presentation.Services;

namespace NexusTerm.Presentation.ViewModels;

public sealed class SessionEntryViewModel : ViewModelBase, IDisposable
{
    [DllImport("user32.dll")]
    private static extern int ShowCursor(bool bShow);
    private readonly Guid? _sessionId;
    private ISessionHost? _host;
    private Session? _session;
    private readonly ProtocolType _protocol;
    private SftpBrowserViewModel? _sftpBrowser;
    private string _title;
    private bool _isClosing;
    private bool _isDisconnected;
    private string? _errorMessage;
    private string _remoteOsInfo = string.Empty;
    private readonly IToastService _toastService;
    private readonly ISessionOutputLogger _outputLogger = new SessionOutputLogger();
    private bool _isRecording;
    private System.Threading.CancellationTokenSource? _reconnectCts;
    private bool _isAutoReconnecting;
    private string _autoReconnectStatus = string.Empty;

    // Parsed OS Info fields
    private string _remoteDist = string.Empty;
    public string RemoteDist
    {
        get => _remoteDist;
        set
        {
            if (SetProperty(ref _remoteDist, value))
            {
                OnPropertyChanged(nameof(ShowServerMetrics));
            }
        }
    }

    private string _remoteVersion = string.Empty;
    public string RemoteVersion
    {
        get => _remoteVersion;
        set => SetProperty(ref _remoteVersion, value);
    }

    private string _remoteKernel = string.Empty;
    public string RemoteKernel
    {
        get => _remoteKernel;
        set => SetProperty(ref _remoteKernel, value);
    }

    private string _remoteHostName = string.Empty;
    public string RemoteHostName
    {
        get => _remoteHostName;
        set => SetProperty(ref _remoteHostName, value);
    }

    private string _remoteUser = string.Empty;
    public string RemoteUser
    {
        get => _remoteUser;
        set => SetProperty(ref _remoteUser, value);
    }

    public SessionEntryViewModel(Guid? sessionId, ISessionHost? host, string title, ProtocolType protocol, IToastService toastService, Session? session = null, SftpBrowserViewModel? sftpBrowser = null)
    {
        _sessionId = sessionId;
        _host = host;
        _title = title;
        _protocol = protocol;
        _toastService = toastService;
        _session = session;
        _sftpBrowser = sftpBrowser;
        
        if (_host != null)
        {
            _host.SessionTerminated += OnSessionTerminated;
            _host.RemoteOsInfoDetected += OnRemoteOsInfoDetected;
            if (!string.IsNullOrEmpty(_host.RemoteOsInfo) && !_host.RemoteOsInfo.StartsWith("Inconnu"))
            {
                RemoteOsInfo = _host.RemoteOsInfo;
            }
        }
        
        if (_sftpBrowser != null)
            _sftpBrowser.ChangeTerminalDirectoryRequested += OnChangeTerminalDirectoryRequested;
        
        CloseCommand = new RelayCommand(Close);
        ReconnectCommand = new AsyncRelayCommand(ReconnectAsync);
        SearchCommand = new RelayCommand(RequestSearch);
        ExportCommand = new RelayCommand(RequestExport);
        ToggleRecordingCommand = new RelayCommand(ToggleRecording);
        CancelAutoReconnectCommand = new RelayCommand(CancelAutoReconnect);
    }

    private void OnRemoteOsInfoDetected(string osInfo)
    {
        if (string.IsNullOrWhiteSpace(osInfo)) return;
        System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
        {
            RemoteOsInfo = osInfo;
        });
    }

    private void OnChangeTerminalDirectoryRequested(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath)) return;
        if (_host != null)
        {
            // Format safe cd command: quote path to handle spaces and special characters
            string escapedPath = directoryPath.Replace("\"", "\\\"");
            _host.SendInput($"cd \"{escapedPath}\"\r");
        }
    }

    private void ParseRemoteOsInfo(string info)
    {
        if (string.IsNullOrEmpty(info)) return;
        var parsed = RemoteDeviceDetectionResult.FromDelimitedString(info);
        RemoteDist = parsed.Name;
        RemoteVersion = parsed.Version;
        RemoteKernel = parsed.KernelOrBuild;
        RemoteHostName = !string.IsNullOrWhiteSpace(parsed.Hostname) 
            ? parsed.Hostname 
            : (_session?.Host ?? _title);
        RemoteUser = !string.IsNullOrWhiteSpace(parsed.Username) 
            ? parsed.Username 
            : "admin";
        RemoteIconEmoji = parsed.IconEmoji;
        IsNetworkDevice = parsed.IsNetworkEquipment;
    }

    private string _remoteIconEmoji = "💻";
    public string RemoteIconEmoji
    {
        get => _remoteIconEmoji;
        set => SetProperty(ref _remoteIconEmoji, value);
    }

    private bool _isNetworkDevice;
    public bool IsNetworkDevice
    {
        get => _isNetworkDevice;
        set => SetProperty(ref _isNetworkDevice, value);
    }

    /// <summary>
    /// Whether server metrics (CPU, RAM, Net speed) should be displayed in the status bar.
    /// Disabled per user request to avoid resource consumption and inaccuracies.
    /// </summary>
    public bool ShowServerMetrics => false;

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public Guid? SessionId => _sessionId;
    public ISessionHost? Host => _host;
    public ProtocolType Protocol => _protocol;
    public Session? Session => _session;
    public SftpBrowserViewModel? SftpBrowser => _sftpBrowser;
    
    public void UpdateSession(Session session)
    {
        _session = session;
        OnPropertyChanged(nameof(Session));
        OnPropertyChanged(nameof(ConnectionInfo));
        OnPropertyChanged(nameof(TabColor));
        OnPropertyChanged(nameof(HasTabColor));
        OnPropertyChanged(nameof(EnvironmentBadge));
        OnPropertyChanged(nameof(HasEnvironmentBadge));
    }

    /// <summary>
    /// Optional hex color accent for the tab (e.g. "#ef4444" for PROD, "#22c55e" for DEV).
    /// Stored in <see cref="Session.Options"/> under key "tab_color".
    /// </summary>
    public string? TabColor =>
        _session?.Options != null && _session.Options.TryGetValue("tab_color", out var c) && !string.IsNullOrWhiteSpace(c)
            ? c
            : null;

    /// <summary>
    /// True when this tab has an explicit color accent configured.
    /// </summary>
    public bool HasTabColor => !string.IsNullOrEmpty(TabColor);

    /// <summary>
    /// Optional environment badge label for the tab (e.g. "PROD", "DEV", "STAGING").
    /// Stored in <see cref="Session.Options"/> under key "env_badge".
    /// </summary>
    public string EnvironmentBadge =>
        _session?.Options != null && _session.Options.TryGetValue("env_badge", out var b) && !string.IsNullOrWhiteSpace(b)
            ? b.Trim().ToUpperInvariant()
            : string.Empty;

    /// <summary>
    /// True when this tab has an environment badge label configured.
    /// </summary>
    public bool HasEnvironmentBadge => !string.IsNullOrEmpty(EnvironmentBadge);

    /// <summary>
    /// Updates the in-memory environment badge and tab color on the underlying session options.
    /// </summary>
    public void SetEnvironmentBadge(string? badge, string? colorHex)
    {
        if (_session == null) return;
        var options = new Dictionary<string, string>(_session.Options);
        if (string.IsNullOrWhiteSpace(badge))
            options.Remove("env_badge");
        else
            options["env_badge"] = badge.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(colorHex))
            options.Remove("tab_color");
        else
            options["tab_color"] = colorHex.Trim();

        UpdateSession(_session.WithDetails(
            _session.Name,
            _session.Host,
            _session.Port,
            _session.CredentialId,
            _session.IconKey,
            _session.UseLegacyMode,
            options,
            _session.FolderPath));
    }

    public string ConnectionInfo => _protocol == ProtocolType.Shell 
        ? "Terminal local" 
        : $"{_protocol} : {_session?.Host ?? "Inconnu"}:{_session?.Port ?? 0}";

    public bool IsDisconnected
    {
        get => _isDisconnected;
        set => SetProperty(ref _isDisconnected, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public string RemoteOsInfo
    {
        get => _remoteOsInfo;
        set
        {
            if (SetProperty(ref _remoteOsInfo, value))
            {
                ParseRemoteOsInfo(value);
            }
        }
    }

    public ICommand CloseCommand { get; }
    public ICommand ReconnectCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand ToggleRecordingCommand { get; }
    public ICommand CancelAutoReconnectCommand { get; }

    public bool IsAutoReconnecting
    {
        get => _isAutoReconnecting;
        private set => SetProperty(ref _isAutoReconnecting, value);
    }

    public string AutoReconnectStatus
    {
        get => _autoReconnectStatus;
        private set => SetProperty(ref _autoReconnectStatus, value);
    }

    public bool IsRecording
    {
        get => _isRecording;
        private set => SetProperty(ref _isRecording, value);
    }

    public event Action<SessionEntryViewModel>? CloseRequested;
    public event Func<SessionEntryViewModel, Task>? ReconnectRequested;
    public event Action<SessionEntryViewModel>? SearchRequested;
    public event Action<SessionEntryViewModel>? ExportRequested;

    private void OnSessionTerminated(string message)
    {
        if (!_isClosing)
        {
            // Marshall to UI thread
            System.Windows.Application.Current.Dispatcher.Invoke(() => 
            {
                // Release any Win32/WPF mouse capture and restore default arrow cursor
                System.Windows.Input.Mouse.Capture(null);
                System.Windows.Input.Mouse.OverrideCursor = null;

                // Ensure the Win32 system cursor visibility count is not negative
                try
                {
                    while (ShowCursor(true) < 0) { }
                }
                catch
                {
                    // Ignore P/Invoke errors
                }

                IsDisconnected = true;
                ErrorMessage = string.IsNullOrEmpty(message)
                    ? LocalizationManager.Format("Msg_SessionDisconnected", Title)
                    : LocalizationManager.LocalizeException(new Exception(message));
                
                // Show toast warning
                _toastService.Warning(LocalizationManager.Format("Msg_SessionDisconnected", Title), LocalizationManager.GetString("Msg_ConnectionLost", "Connexion perdue"));
                
                // Play warning sound
                System.Media.SystemSounds.Hand.Play();

                // Start smart exponential-backoff auto-reconnect for remote sessions
                StartAutoReconnectIfEnabled();
            });
        }
    }

    private void StartAutoReconnectIfEnabled()
    {
        if (_isClosing || _protocol is ProtocolType.Shell or ProtocolType.None || ReconnectRequested == null)
            return;

        bool enabled = true;
        int maxAttempts = 5;
        int initialDelaySeconds = 3;

        try
        {
            if (System.Windows.Application.Current is App app &&
                app.ServiceProvider.GetService(typeof(ISettingsRepository)) is ISettingsRepository settingsRepo)
            {
                var settings = settingsRepo.LoadSettings();
                enabled = settings.AutoReconnectEnabled;
                maxAttempts = Math.Clamp(settings.AutoReconnectMaxAttempts, 1, 20);
                initialDelaySeconds = Math.Clamp(settings.AutoReconnectInitialDelaySeconds, 1, 60);
            }
        }
        catch
        {
            // Fall back to defaults
        }

        if (!enabled)
            return;

        CancelAutoReconnect();
        var cts = new System.Threading.CancellationTokenSource();
        _reconnectCts = cts;
        IsAutoReconnecting = true;

        _ = RunAutoReconnectLoopAsync(maxAttempts, initialDelaySeconds, cts.Token);
    }

    private async Task RunAutoReconnectLoopAsync(int maxAttempts, int initialDelaySeconds, System.Threading.CancellationToken ct)
    {
        try
        {
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                int delaySeconds = (int)Math.Min(initialDelaySeconds * Math.Pow(2, attempt - 1), 60);

                for (int remaining = delaySeconds; remaining > 0; remaining--)
                {
                    ct.ThrowIfCancellationRequested();
                    System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        AutoReconnectStatus = $"Reconnexion dans {remaining}s ({attempt}/{maxAttempts})...";
                    });
                    await Task.Delay(1000, ct);
                }

                ct.ThrowIfCancellationRequested();
                System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                {
                    AutoReconnectStatus = $"Reconnexion en cours ({attempt}/{maxAttempts})...";
                });

                if (ReconnectRequested != null)
                {
                    await ReconnectRequested.Invoke(this);
                }

                if (!IsDisconnected)
                {
                    return;
                }
            }

            System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
            {
                AutoReconnectStatus = $"Échec après {maxAttempts} tentatives.";
                IsAutoReconnecting = false;
            });
        }
        catch (OperationCanceledException)
        {
            System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
            {
                AutoReconnectStatus = string.Empty;
                IsAutoReconnecting = false;
            });
        }
    }

    public void CancelAutoReconnect()
    {
        var cts = _reconnectCts;
        _reconnectCts = null;
        if (cts != null)
        {
            cts.Cancel();
            cts.Dispose();
        }
        IsAutoReconnecting = false;
        AutoReconnectStatus = string.Empty;
    }

    private async Task ReconnectAsync()
    {
        if (ReconnectRequested != null)
        {
            await ReconnectRequested.Invoke(this);
        }
    }

    private void RequestSearch()
    {
        SearchRequested?.Invoke(this);
    }

    private void RequestExport()
    {
        ExportRequested?.Invoke(this);
    }

    private void ToggleRecording()
    {
        if (IsRecording)
        {
            StopRecording(showToast: true);
        }
        else
        {
            StartRecording();
        }
    }

    private void StartRecording()
    {
        if (_host == null || IsRecording) return;

        string? outputDir = null;
        try
        {
            if (System.Windows.Application.Current is App app &&
                app.ServiceProvider.GetService(typeof(ISettingsRepository)) is ISettingsRepository settingsRepo)
            {
                var configuredDir = settingsRepo.LoadSettings().SessionLogDirectory;
                if (!string.IsNullOrWhiteSpace(configuredDir))
                {
                    outputDir = configuredDir;
                }
            }
        }
        catch
        {
            // Fall back to default SessionLogs directory
        }

        string filePath = _outputLogger.Start(Title, _session?.Host, outputDir);
        _host.DataReceived += OnHostDataReceived;
        IsRecording = true;

        _toastService.Show(
            System.IO.Path.GetFileName(filePath),
            LocalizationManager.GetString("Terminal_StartLog", "Enregistrement démarré"));
    }

    private void StopRecording(bool showToast)
    {
        if (_host != null)
        {
            _host.DataReceived -= OnHostDataReceived;
        }

        if (!IsRecording && !_outputLogger.IsRecording) return;

        string? filePath = _outputLogger.CurrentFilePath;
        _outputLogger.Stop();
        IsRecording = false;

        if (showToast && !string.IsNullOrEmpty(filePath))
        {
            _toastService.Show(
                System.IO.Path.GetFileName(filePath),
                LocalizationManager.GetString("Terminal_StopLog", "Enregistrement arrêté"));
        }
    }

    private void OnHostDataReceived(string data)
    {
        _outputLogger.Append(data);
    }

    private void Close()
    {
        CloseRequested?.Invoke(this);
    }

    public void Dispose()
    {
        if (_isClosing) return;
        _isClosing = true;
        CancelAutoReconnect();
        DetachHost();
        _outputLogger.Dispose();
        _sftpBrowser?.Dispose();
    }

    public void DetachHost()
    {
        StopRecording(showToast: false);
        if (_host != null)
        {
            _host.SessionTerminated -= OnSessionTerminated;
            _host.RemoteOsInfoDetected -= OnRemoteOsInfoDetected;
            _host.Dispose();
            _host = null;
        }
    }

    public void SetHost(ISessionHost host)
    {
        DetachHost();
        _host = host;
        if (_host != null)
        {
            _host.SessionTerminated += OnSessionTerminated;
            _host.RemoteOsInfoDetected += OnRemoteOsInfoDetected;
            CancelAutoReconnect();
            IsDisconnected = false;
            ErrorMessage = null;
            if (!string.IsNullOrEmpty(_host.RemoteOsInfo) && !_host.RemoteOsInfo.StartsWith("Inconnu"))
            {
                RemoteOsInfo = _host.RemoteOsInfo;
            }
        }
        OnPropertyChanged(nameof(Host));
    }

    public void ClearSftpBrowser()
    {
        if (_sftpBrowser != null)
        {
            _sftpBrowser.ChangeTerminalDirectoryRequested -= OnChangeTerminalDirectoryRequested;
            _sftpBrowser.Dispose();
            SetProperty(ref _sftpBrowser, null, nameof(SftpBrowser));
        }
    }

    public void SetSftpBrowser(SftpBrowserViewModel newSftpBrowser)
    {
        ClearSftpBrowser();
        _sftpBrowser = newSftpBrowser;
        if (_sftpBrowser != null)
        {
            _sftpBrowser.ChangeTerminalDirectoryRequested += OnChangeTerminalDirectoryRequested;
        }
        OnPropertyChanged(nameof(SftpBrowser));
    }
}
