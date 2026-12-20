using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using Microsoft.Extensions.Logging;
using NexusTerm.Presentation.Core;
using NexusTerm.Presentation.Services;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// Root ViewModel for the application. Acts as a thin orchestrator that wires
/// <see cref="TabManagerViewModel"/> and <see cref="ConnectionViewModel"/> together
/// and exposes their members to the XAML layer via pass-through properties and commands.
/// </summary>
public sealed class MainWindowViewModel : ViewModelBase, IDisposable
{
    private readonly CredentialManagerViewModel _credentialManager;
    private readonly Func<SettingsViewModel> _settingsFactory;
    private readonly Func<CommandLibraryViewModel> _commandLibraryFactory;
    private readonly SidebarViewModel _sidebar;
    private readonly IToastService _toastService;
    private readonly ISettingsRepository _settingsRepository;
    private readonly ISessionRepository _sessionRepository;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly IEventAggregator _eventAggregator;
    private readonly CommandPaletteViewModel _commandPalette;
    private readonly TabManagerViewModel _tabManager;
    private readonly ConnectionViewModel _connection;

    private AppSettings _settings;
    private ObservableCollection<Session> _recentSessions = new();
    private bool _isCredentialsViewActive = true;
    private object _activeView;
    private bool _isSidebarExpanded = true;



    /// <summary>
    /// Initializes a new instance of <see cref="MainWindowViewModel"/>.
    /// </summary>
    /// <param name="credentialManager">The credential manager view model (singleton).</param>
    /// <param name="settingsFactory">Factory that creates a new <see cref="SettingsViewModel"/> on demand.</param>
    /// <param name="commandLibraryFactory">Factory that creates a new <see cref="CommandLibraryViewModel"/> on demand.</param>
    /// <param name="sidebar">The sidebar view model (singleton).</param>
    /// <param name="commandPalette">The command palette view model (singleton).</param>
    /// <param name="toastService">Service for user-visible toast notifications.</param>
    /// <param name="settingsRepository">Repository for loading and persisting application settings.</param>
    /// <param name="sessionRepository">Repository used to load the recent sessions list.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="eventAggregator">Pub/sub bus for decoupled ViewModel communication.</param>
    /// <param name="tabManager">Sub-VM that manages the open session tab collection.</param>
    /// <param name="connection">Sub-VM that owns all connection and reconnection logic.</param>
    public MainWindowViewModel(
        CredentialManagerViewModel credentialManager,
        Func<SettingsViewModel> settingsFactory,
        Func<CommandLibraryViewModel> commandLibraryFactory,
        SidebarViewModel sidebar,
        CommandPaletteViewModel commandPalette,
        IToastService toastService,
        ISettingsRepository settingsRepository,
        ISessionRepository sessionRepository,
        ILogger<MainWindowViewModel> logger,
        IEventAggregator eventAggregator,
        TabManagerViewModel tabManager,
        ConnectionViewModel connection)
    {
        _credentialManager = credentialManager;
        _settingsFactory = settingsFactory;
        _commandLibraryFactory = commandLibraryFactory;
        _sidebar = sidebar;
        _commandPalette = commandPalette;
        _toastService = toastService;
        _settingsRepository = settingsRepository;
        _sessionRepository = sessionRepository;
        _logger = logger;
        _eventAggregator = eventAggregator;
        _tabManager = tabManager;
        _connection = connection;

        _settings = _settingsRepository.LoadSettings();
        _activeView = credentialManager;

        // ── Commands ──────────────────────────────────────────────────
        SwitchViewCommand = new RelayCommand(SwitchView);
        OpenCredentialManagerCommand = new RelayCommand(
            () => _eventAggregator.Publish(new ShowCredentialManagerMessage(_credentialManager)));
        OpenCommandLibraryCommand = new RelayCommand(() =>
        {
            var cmdLibVm = _commandLibraryFactory();
            _eventAggregator.Publish(new ShowCommandLibraryMessage(cmdLibVm));
        });
        NewSessionCommand = new RelayCommand(parameter => Sidebar.RequestNewSession(parameter as SessionTreeNodeViewModel));
        DeleteSessionCommand = Sidebar.DeleteSessionCommand;
        MinimizeCommand = new RelayCommand(() =>
        {
            if (System.Windows.Application.Current.MainWindow != null)
            {
                System.Windows.Application.Current.MainWindow.WindowState = System.Windows.WindowState.Minimized;
            }
        });
        ExitCommand = new RelayCommand(() => System.Windows.Application.Current.Shutdown());
        OpenSettingsCommand = new RelayCommand(() =>
        {
            var settingsVm = _settingsFactory();
            _eventAggregator.Publish(new ShowSettingsMessage(settingsVm));
            RefreshSettings();
        });
        OpenAboutCommand = new RelayCommand(() => _eventAggregator.Publish(new ShowAboutMessage()));
        OpenIconManagerCommand = new RelayCommand(() => _eventAggregator.Publish(new ShowIconManagerMessage()));

        // Sidebar tree commands delegated directly to SidebarViewModel.
        NewFolderCommand = Sidebar.NewFolderCommand;
        RenameFolderCommand = Sidebar.RenameFolderCommand;
        DeleteFolderCommand = Sidebar.DeleteFolderCommand;
        MoveSessionToFolderCommand = Sidebar.MoveSessionToFolderCommand;
        ExpandAllCommand = Sidebar.ExpandAllCommand;
        CollapseAllCommand = Sidebar.CollapseAllCommand;
        ChangeNodeIconCommand = Sidebar.ChangeNodeIconCommand;
        ConnectTreeNodeCommand = Sidebar.ConnectTreeNodeCommand;
        ToggleSidebarCommand = new RelayCommand(() => IsSidebarExpanded = !IsSidebarExpanded);

        // Commands owned by ConnectionViewModel — exposed with the same name for XAML compatibility.
        ShowCommandPaletteCommand = _connection.ShowCommandPaletteCommand;
        StartLocalTerminalCommand = _connection.StartLocalTerminalCommand;
        ConnectRecentSessionCommand = _connection.ConnectRecentSessionCommand;
        EditSessionCommand = _connection.EditSessionCommand;

        // Tab Navigation & Management commands
        NextTabCommand = new RelayCommand(() => _tabManager.NextTab());
        PreviousTabCommand = new RelayCommand(() => _tabManager.PreviousTab());
        CloseOtherTabsCommand = new RelayCommand(p =>
        {
            if (p is SessionEntryViewModel targetTab)
            {
                _tabManager.CloseOtherTabs(targetTab);
            }
        });
        CloseAllTabsCommand = new RelayCommand(() => _tabManager.CloseAllTabs());

        // ── Event Aggregator subscriptions ────────────────────────────
        // Refresh the recent sessions list each time a new session is opened.
        _eventAggregator.Subscribe<SessionConnectedMessage>(this, async msg =>
        {
            try
            {
                await LoadRecentSessionsAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load recent sessions after connection");
            }
        });

        // ── Add permanent Home tab ────────────────────────────────────
        var homeVm = new SessionEntryViewModel(null, null, "Home", ProtocolType.None, _toastService);
        _tabManager.AddSession(homeVm);
        _tabManager.SelectedSession = _tabManager.Sessions[0];

        // ── Background initialization ─────────────────────────────────
        _ = InitializeBackgroundAsync();

        _tabManager.PropertyChanged += (sender, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(TabManagerViewModel.SelectedSession):
                    OnPropertyChanged(nameof(SelectedSession));
                    break;
                case nameof(TabManagerViewModel.IsSessionsTabActive):
                    OnPropertyChanged(nameof(IsSessionsTabActive));
                    break;
                case nameof(TabManagerViewModel.IsSftpTabActive):
                    OnPropertyChanged(nameof(IsSftpTabActive));
                    break;
                case nameof(TabManagerViewModel.IsOutilsTabActive):
                    OnPropertyChanged(nameof(IsOutilsTabActive));
                    break;
            }
        };
    }

    private async Task InitializeBackgroundAsync()
    {
        try
        {
            await _sidebar.InitializeAsync();
            await System.Windows.Application.Current.Dispatcher.InvokeAsync(
                _tabManager.UpdateSidebarActiveSessions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize sidebar");
        }

        try
        {
            await LoadRecentSessionsAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load recent sessions on startup");
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Sub-ViewModels
    // ─────────────────────────────────────────────────────────────────

    /// <summary>Gets the tab manager sub-VM (advanced binding scenarios).</summary>
    public TabManagerViewModel TabManager => _tabManager;

    /// <summary>Gets the connection logic sub-VM (advanced binding scenarios).</summary>
    public ConnectionViewModel Connection => _connection;

    // ─────────────────────────────────────────────────────────────────
    // Pass-through Properties — preserve the existing XAML binding surface
    // ─────────────────────────────────────────────────────────────────

    /// <summary>Gets the collection of open session tabs.</summary>
    public ObservableCollection<SessionEntryViewModel> Sessions => _tabManager.Sessions;

    /// <summary>Gets or sets the currently active session tab.</summary>
    public SessionEntryViewModel? SelectedSession
    {
        get => _tabManager.SelectedSession;
        set => _tabManager.SelectedSession = value;
    }

    /// <summary>Gets or sets whether the Sessions tree panel is visible.</summary>
    public bool IsSessionsTabActive
    {
        get => _tabManager.IsSessionsTabActive;
        set => _tabManager.IsSessionsTabActive = value;
    }

    /// <summary>Gets or sets whether the SFTP browser panel is visible.</summary>
    public bool IsSftpTabActive
    {
        get => _tabManager.IsSftpTabActive;
        set => _tabManager.IsSftpTabActive = value;
    }

    /// <summary>Gets or sets whether the Outils panel is visible.</summary>
    public bool IsOutilsTabActive
    {
        get => _tabManager.IsOutilsTabActive;
        set => _tabManager.IsOutilsTabActive = value;
    }

    /// <summary>
    /// Forwards the in-terminal search event from <see cref="TabManagerViewModel"/>
    /// so that <see cref="MainWindow"/> can locate and activate the matching <c>SessionHostControl</c>.
    /// </summary>
    public event Action<SessionEntryViewModel>? SearchRequested
    {
        add => _tabManager.SearchRequested += value;
        remove => _tabManager.SearchRequested -= value;
    }

    /// <summary>
    /// Forwards the export request event from TabManagerViewModel
    /// so that MainWindow can locate the matching SessionHostControl and run ExportSessionTextAsync.
    /// </summary>
    public event Action<SessionEntryViewModel>? ExportRequested
    {
        add => _tabManager.ExportRequested += value;
        remove => _tabManager.ExportRequested -= value;
    }

    // ─────────────────────────────────────────────────────────────────
    // Own Properties
    // ─────────────────────────────────────────────────────────────────

    /// <summary>Gets the current application settings (reloaded when the settings window closes).</summary>
    public AppSettings Settings
    {
        get => _settings;
        private set => SetProperty(ref _settings, value);
    }

    /// <summary>Reloads settings from the repository.</summary>
    public void RefreshSettings()
    {
        Settings = _settingsRepository.LoadSettings();
    }

    /// <summary>Gets the five most recently used sessions for display on the Home tab.</summary>
    public ObservableCollection<Session> RecentSessions
    {
        get => _recentSessions;
        set => SetProperty(ref _recentSessions, value);
    }

    /// <summary>Gets the credential manager view model.</summary>
    public CredentialManagerViewModel CredentialManager => _credentialManager;

    /// <summary>Gets the sidebar view model.</summary>
    public SidebarViewModel Sidebar => _sidebar;

    /// <summary>Gets the command palette view model.</summary>
    public CommandPaletteViewModel CommandPalette => _commandPalette;

    /// <summary>Gets the toast notification service.</summary>
    public IToastService ToastService => _toastService;

    /// <summary>Gets the flat session tree nodes exposed to the sidebar ListBox.</summary>
    public ObservableCollection<SessionTreeNodeViewModel> SessionTreeNodes => _sidebar.SessionTree;

    /// <summary>Gets or sets whether the sidebar content panel is visible.</summary>
    public bool IsSidebarExpanded
    {
        get => _isSidebarExpanded;
        set => SetProperty(ref _isSidebarExpanded, value);
    }

    /// <summary>Gets or sets whether the Credentials content view is active.</summary>
    public bool IsCredentialsViewActive
    {
        get => _isCredentialsViewActive;
        set => SetProperty(ref _isCredentialsViewActive, value);
    }

    /// <summary>Gets or sets the active view object (for content area switching).</summary>
    public object ActiveView
    {
        get => _activeView;
        set => SetProperty(ref _activeView, value);
    }

    // ─────────────────────────────────────────────────────────────────
    // Commands
    // ─────────────────────────────────────────────────────────────────

    /// <summary>Gets the command that switches the content view (Credentials ↔ Sessions).</summary>
    public ICommand SwitchViewCommand { get; }

    /// <summary>Gets the command that opens the Credential Manager window.</summary>
    public ICommand OpenCredentialManagerCommand { get; }

    /// <summary>Gets the command that opens the Command Library window.</summary>
    public ICommand OpenCommandLibraryCommand { get; }

    /// <summary>Gets the command that opens the Settings window.</summary>
    public ICommand OpenSettingsCommand { get; }

    /// <summary>Gets the command that opens the About window.</summary>
    public ICommand OpenAboutCommand { get; }

    /// <summary>Gets the command that opens the Icon Manager.</summary>
    public ICommand OpenIconManagerCommand { get; }

    /// <summary>Gets the command that opens the New Session dialog.</summary>
    public ICommand NewSessionCommand { get; }

    /// <summary>Gets the command that opens the Edit Session dialog for a selected node.</summary>
    public ICommand EditSessionCommand { get; }

    /// <summary>Gets the command that deletes the selected session from the sidebar.</summary>
    public ICommand DeleteSessionCommand { get; }

    /// <summary>Gets the command that minimizes the application window.</summary>
    public ICommand MinimizeCommand { get; }

    /// <summary>Gets the command that exits the application.</summary>
    public ICommand ExitCommand { get; }

    /// <summary>Gets the command that creates a new folder in the sidebar.</summary>
    public ICommand NewFolderCommand { get; }

    /// <summary>Gets the command that renames the selected sidebar folder.</summary>
    public ICommand RenameFolderCommand { get; }

    /// <summary>Gets the command that deletes the selected sidebar folder.</summary>
    public ICommand DeleteFolderCommand { get; }

    /// <summary>Gets the command that moves a session to a different folder.</summary>
    public ICommand MoveSessionToFolderCommand { get; }

    /// <summary>Gets the command that expands all sidebar folders.</summary>
    public ICommand ExpandAllCommand { get; }

    /// <summary>Gets the command that collapses all sidebar folders.</summary>
    public ICommand CollapseAllCommand { get; }

    /// <summary>Gets the command that changes the icon of a sidebar node.</summary>
    public ICommand ChangeNodeIconCommand { get; }

    /// <summary>Gets the command that connects to the selected sidebar tree node.</summary>
    public ICommand ConnectTreeNodeCommand { get; }

    /// <summary>Gets the command that toggles the sidebar expand/collapse state.</summary>
    public ICommand ToggleSidebarCommand { get; }

    /// <summary>Gets the command that shows the command palette overlay (Ctrl+P).</summary>
    public ICommand ShowCommandPaletteCommand { get; }

    /// <summary>Gets the command that starts a new local shell terminal tab (Ctrl+T).</summary>
    public ICommand StartLocalTerminalCommand { get; }

    /// <summary>Gets the command that connects to a recently used session by its ID.</summary>
    public ICommand ConnectRecentSessionCommand { get; }

    /// <summary>Gets the command that selects the next open session tab (Ctrl+Tab).</summary>
    public ICommand NextTabCommand { get; }

    /// <summary>Gets the command that selects the previous open session tab (Ctrl+Shift+Tab).</summary>
    public ICommand PreviousTabCommand { get; }

    /// <summary>Gets the command that closes all session tabs except the specified one.</summary>
    public ICommand CloseOtherTabsCommand { get; }

    /// <summary>Gets the command that closes all open session tabs except the Home tab.</summary>
    public ICommand CloseAllTabsCommand { get; }



    // ─────────────────────────────────────────────────────────────────
    // Recent Sessions
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Loads (or refreshes) the five most recently used sessions from the repository.
    /// </summary>
    public async Task LoadRecentSessionsAsync()
    {
        try
        {
            var allSessions = await _sessionRepository.GetAllAsync(decryptOptions: false);
            var recent = allSessions
                .Where(s => s.LastConnectedAt.HasValue)
                .OrderByDescending(s => s.LastConnectedAt)
                .Take(5)
                .ToList();

            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
            {
                RecentSessions.Clear();
                foreach (var s in recent)
                {
                    RecentSessions.Add(s);
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load recent sessions");
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Private Helpers
    // ─────────────────────────────────────────────────────────────────

    private void SwitchView(object? parameter)
    {
        if (parameter is string viewName)
        {
            if (viewName == "Credentials")
            {
                ActiveView = _credentialManager;
                IsCredentialsViewActive = true;
            }
            else
            {
                IsCredentialsViewActive = false;
            }
        }
    }

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
    /// </summary>
    public void Dispose()
    {
        _eventAggregator.Unsubscribe(this);
    }
}
