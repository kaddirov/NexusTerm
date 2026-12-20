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
            });
        }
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

    private void Close()
    {
        CloseRequested?.Invoke(this);
    }

    public void Dispose()
    {
        if (_isClosing) return;
        _isClosing = true;
        DetachHost();
        _sftpBrowser?.Dispose();
    }

    public void DetachHost()
    {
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
