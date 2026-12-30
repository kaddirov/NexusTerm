using System.Linq;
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
/// Owns all session connection, reconnection, and SFTP-initialization logic.
/// Extracted from <see cref="MainWindowViewModel"/> to give it a single, focused responsibility.
/// </summary>
public sealed class ConnectionViewModel : ViewModelBase
{
    private readonly SessionManager _sessionManager;
    private readonly ISessionRepository _sessionRepository;
    private readonly Func<ISftpService, SftpBrowserViewModel> _sftpBrowserFactory;
    private readonly TabManagerViewModel _tabManager;
    private readonly SidebarViewModel _sidebar;
    private readonly IToastService _toastService;
    private readonly ILogger<ConnectionViewModel> _logger;
    private readonly IEventAggregator _eventAggregator;
    private readonly CommandPaletteViewModel _commandPalette;
    private readonly Func<NewSessionViewModel> _newSessionFactory;

    /// <summary>
    /// Initializes a new instance of <see cref="ConnectionViewModel"/>.
    /// </summary>
    /// <param name="sessionManager">Application service that handles the actual protocol connection.</param>
    /// <param name="sessionRepository">Persistence layer for reading and saving sessions.</param>
    /// <param name="sftpBrowserFactory">Factory that creates a new <see cref="SftpBrowserViewModel"/> for a given SFTP service.</param>
    /// <param name="tabManager">The tab manager that owns the open session collection.</param>
    /// <param name="sidebar">The sidebar view model, used to refresh the session tree after edits.</param>
    /// <param name="toastService">Service for showing user-visible notifications.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="eventAggregator">Pub/sub bus for decoupled ViewModel communication.</param>
    /// <param name="commandPalette">The command palette view model to populate on demand.</param>
    /// <param name="newSessionFactory">Factory that creates a blank or pre-filled <see cref="NewSessionViewModel"/>.</param>
    public ConnectionViewModel(
        SessionManager sessionManager,
        ISessionRepository sessionRepository,
        Func<ISftpService, SftpBrowserViewModel> sftpBrowserFactory,
        TabManagerViewModel tabManager,
        SidebarViewModel sidebar,
        IToastService toastService,
        ILogger<ConnectionViewModel> logger,
        IEventAggregator eventAggregator,
        CommandPaletteViewModel commandPalette,
        Func<NewSessionViewModel> newSessionFactory)
    {
        _sessionManager = sessionManager;
        _sessionRepository = sessionRepository;
        _sftpBrowserFactory = sftpBrowserFactory;
        _tabManager = tabManager;
        _sidebar = sidebar;
        _toastService = toastService;
        _logger = logger;
        _eventAggregator = eventAggregator;
        _commandPalette = commandPalette;
        _newSessionFactory = newSessionFactory;

        StartLocalTerminalCommand = new AsyncRelayCommand(StartLocalTerminalAsync);
        ShowCommandPaletteCommand = new AsyncRelayCommand(ShowCommandPaletteAsync);
        EditSessionCommand = new AsyncRelayCommand(EditSessionAsync);
        ConnectRecentSessionCommand = new AsyncRelayCommand(async param =>
        {
            if (param is Guid sessionId)
            {
                await ConnectSidebarSessionAsync(sessionId);
            }
        });

        // Respond to sidebar double-click / tree-node connect requests.
        _eventAggregator.Subscribe<SessionConnectMessage>(
            this,
            async msg => await ConnectSidebarSessionAsync(msg.SessionId));

        // When TabManagerViewModel removes a session, unsubscribe our ReconnectRequested handler.
        _tabManager.SessionRemoved += vm => vm.ReconnectRequested -= HandleReconnectRequestedAsync;
    }

    // ─────────────────────────────────────────────────────────────────
    // Commands
    // ─────────────────────────────────────────────────────────────────

    /// <summary>Gets the command that opens a new local shell terminal tab.</summary>
    public ICommand StartLocalTerminalCommand { get; }

    /// <summary>Gets the command that shows the command palette overlay.</summary>
    public ICommand ShowCommandPaletteCommand { get; }

    /// <summary>Gets the command that opens the Edit Session dialog for a selected sidebar node.</summary>
    public ICommand EditSessionCommand { get; }

    /// <summary>Gets the command that connects to a session identified by its <see cref="Guid"/> parameter.</summary>
    public ICommand ConnectRecentSessionCommand { get; }

    // ─────────────────────────────────────────────────────────────────
    // Public Entry Points
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Handles a connection request originating from the New Session dialog.
    /// Builds a transient <see cref="Session"/> and opens it as a new tab.
    /// </summary>
    /// <param name="request">The connection parameters submitted by the dialog.</param>
    public async Task HandleNewSessionConnectAsync(NewSessionConnectRequest request)
    {
        try
        {
            var session = new Session(
                name: request.SessionName,
                host: request.Host,
                port: request.Port,
                protocol: request.Protocol,
                id: null,
                credentialId: request.CredentialId,
                iconKey: request.IconKey,
                useLegacyMode: request.UseLegacyMode,
                options: request.Options,
                folderPath: request.FolderPath);

            await OpenSessionInternalAsync(session);
            await _sidebar.InitializeAsync();
            _tabManager.UpdateSidebarActiveSessions();
        }
        catch (TimeoutException ex)
        {
            _logger.LogWarning(ex, "Timeout when connecting to session from New Session dialog");
            _toastService.Error(LocalizationManager.GetString("Msg_ConnectionTimeout", "Délai d'attente dépassé (Timeout)."), LocalizationManager.GetString("Msg_ConnectionError", "Erreur de Connexion"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception when connecting to session from New Session dialog");
            _toastService.Error(LocalizationManager.LocalizeException(ex), LocalizationManager.GetString("Msg_ConnectionError", "Erreur de Connexion"));
        }
    }

    /// <summary>
    /// Saves the new session configuration directly to repository without launching/connecting it.
    /// </summary>
    public async Task HandleNewSessionSaveOnlyAsync(NewSessionConnectRequest request)
    {
        try
        {
            var session = new Session(
                name: request.SessionName,
                host: request.Host,
                port: request.Port,
                protocol: request.Protocol,
                id: null,
                credentialId: request.CredentialId,
                iconKey: request.IconKey,
                useLegacyMode: request.UseLegacyMode,
                options: request.Options,
                folderPath: request.FolderPath);

            await _sessionRepository.SaveAsync(session);
            await _sidebar.InitializeAsync();
            _tabManager.UpdateSidebarActiveSessions();
            _toastService.Success(LocalizationManager.Format("Msg_SessionSaved", session.Name), LocalizationManager.GetString("Common_Success", "Succès"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception when saving session from New Session dialog");
            _toastService.Error(LocalizationManager.Format("Msg_SessionSaveFailed", ex.Message));
        }
    }

    /// <summary>
    /// Connects to an existing persisted session by its unique identifier.
    /// Called via <see cref="SessionConnectMessage"/> and by the recent sessions list.
    /// </summary>
    /// <param name="sessionId">The ID of the session to connect to.</param>
    public async Task ConnectSidebarSessionAsync(Guid sessionId)
    {
        try
        {
            var session = await _sessionRepository.GetByIdAsync(sessionId);
            if (session != null)
            {
                await OpenSessionInternalAsync(session, saveSession: true);
            }
        }
        catch (TimeoutException)
        {
            _toastService.Warning(LocalizationManager.GetString("Msg_ConnectionTimeout", "Délai de connexion dépassé."), LocalizationManager.GetString("Common_Warning", "Attention"));
        }
        catch (Exception ex)
        {
            _toastService.Error(LocalizationManager.LocalizeException(ex), LocalizationManager.GetString("Msg_ConnectionError", "Erreur Connexion"));
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Private — Connection Core
    // ─────────────────────────────────────────────────────────────────

    private async Task OpenSessionInternalAsync(Session session, bool saveSession = true)
    {
        try
        {
            var result = await _sessionManager.ConnectAsync(session);

            SftpBrowserViewModel? sftpVm = null;
            if (result.SftpService != null && result.SftpConnectTask != null)
            {
                sftpVm = _sftpBrowserFactory(result.SftpService);
            }

            var sessionVm = new SessionEntryViewModel(
                session.Id, result.Host, session.Name, session.Protocol, _toastService, session, sftpVm);

            if (result.Host != null && !string.IsNullOrEmpty(result.Host.RemoteOsInfo))
            {
                sessionVm.RemoteOsInfo = result.Host.RemoteOsInfo;
            }

            sessionVm.ReconnectRequested += HandleReconnectRequestedAsync;
            _tabManager.AddSession(sessionVm);

            if (sftpVm != null && result.SftpConnectTask != null)
            {
                if (sessionVm.IsNetworkDevice)
                {
                    // Skip SFTP UI and initialization for detected network devices (switches/routers).
                    sessionVm.ClearSftpBrowser();
                    _ = result.SftpConnectTask.ContinueWith(
                        t => _ = t.Exception,
                        System.Threading.CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default);
                }
                else
                {
                    _ = InitializeSftpVmAsync(sessionVm, result.SftpConnectTask);
                }
            }

            _tabManager.SelectedSession = sessionVm;

            session.MarkConnected();
            if (saveSession)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _sessionRepository.SaveAsync(session);
                        _eventAggregator.Publish(new SessionConnectedMessage());
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to persist last connected timestamp for session '{SessionName}'", session.Name);
                    }
                });
            }

            _toastService.Success(LocalizationManager.Format("Msg_ConnectionSuccess", session.Name), LocalizationManager.GetString("Msg_ConnectionEstablished", "Connexion Établie"));
        }
        catch (TimeoutException ex)
        {
            _logger.LogWarning(ex, "Timeout connecting to session '{SessionName}'", session.Name);
            AddErrorSessionTab(session,
                $"{LocalizationManager.GetString("Msg_ConnectionTimeout", "Délai d'attente dépassé (Timeout).")}\n\n{LocalizationManager.LocalizeException(ex)}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to connect to session '{SessionName}'", session.Name);
            AddErrorSessionTab(session, $"{LocalizationManager.Format("Msg_ConnectionFailed", session.Name)}\n\n{LocalizationManager.LocalizeException(ex)}");
        }
    }

    /// <summary>Creates an error-state session tab when a connection attempt fails.</summary>
    private void AddErrorSessionTab(Session session, string errorMessage)
    {
        var sessionVm = new SessionEntryViewModel(
            session.Id, null, session.Name, session.Protocol, _toastService, session, null);

        sessionVm.ReconnectRequested += HandleReconnectRequestedAsync;
        sessionVm.IsDisconnected = true;
        sessionVm.ErrorMessage = errorMessage;
        _tabManager.AddSession(sessionVm);
        _tabManager.SelectedSession = sessionVm;
    }

    private async Task HandleReconnectRequestedAsync(SessionEntryViewModel vm)
    {
        if (vm.Session == null)
        {
            return;
        }

        try
        {
            var session = await _sessionRepository.GetByIdAsync(vm.Session.Id);
            if (session != null)
            {
                vm.UpdateSession(session);
            }

            var result = await _sessionManager.ConnectAsync(vm.Session);

            SftpBrowserViewModel? sftpVm = null;
            if (result.SftpService != null && result.SftpConnectTask != null)
            {
                sftpVm = _sftpBrowserFactory(result.SftpService);
            }

            vm.SetHost(result.Host);

            if (result.Host != null && !string.IsNullOrEmpty(result.Host.RemoteOsInfo))
            {
                vm.RemoteOsInfo = result.Host.RemoteOsInfo;
            }

            if (sftpVm != null && result.SftpConnectTask != null)
            {
                vm.SetSftpBrowser(sftpVm);
                _ = InitializeSftpVmAsync(vm, result.SftpConnectTask);
            }
        }
        catch (TimeoutException ex)
        {
            _logger.LogWarning(ex, "Failed to reconnect (Timeout) for session '{SessionName}'", vm.Title);
            vm.ErrorMessage = $"Délai de reconnexion dépassé.\nModifiez le délai dans les paramètres si nécessaire.\n\nDétail : {ex.Message}";
            vm.IsDisconnected = true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to reconnect for session '{SessionName}'", vm.Title);
            vm.ErrorMessage = $"Reconnection failed: {ex.Message}";
            vm.IsDisconnected = true;
        }
    }

    private async Task InitializeSftpVmAsync(SessionEntryViewModel sessionVm, Task connectTask)
    {
        try
        {
            await connectTask; // Always observe the exception first.

            var vm = sessionVm.SftpBrowser;
            if (vm == null)
            {
                return;
            }

            vm.IsLoading = true;
            await vm.InitializeAsync();

            // Activate SFTP tab only after connection + initialization succeed and host is not a network device.
            if (sessionVm.IsNetworkDevice)
            {
                sessionVm.ClearSftpBrowser();
                return;
            }

            if (_tabManager.SelectedSession == sessionVm && sessionVm.SftpBrowser != null)
            {
                _tabManager.IsSftpTabActive = true;
                _tabManager.IsSessionsTabActive = false;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SFTP Initialization failed for session '{SessionName}'", sessionVm.Title);
            sessionVm.ClearSftpBrowser();

            // Push the user back to the Sessions tab if they were on SFTP and it failed.
            if (_tabManager.SelectedSession == sessionVm && _tabManager.IsSftpTabActive)
            {
                _tabManager.IsSftpTabActive = false;
                _tabManager.IsSessionsTabActive = true;
            }
        }
        finally
        {
            if (sessionVm.SftpBrowser != null)
            {
                sessionVm.SftpBrowser.IsLoading = false;
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Private — Command Implementations
    // ─────────────────────────────────────────────────────────────────

    private async Task StartLocalTerminalAsync()
    {
        try
        {
            var session = new Session(
                name: "Local Terminal",
                host: "localhost",
                port: 0,
                protocol: ProtocolType.Shell,
                credentialId: null);

            await OpenSessionInternalAsync(session, saveSession: false);
        }
        catch (Exception ex)
        {
            _toastService.Error(LocalizationManager.Format("Msg_LocalTerminalFailed", LocalizationManager.LocalizeException(ex)));
        }
    }

    private async Task ShowCommandPaletteAsync()
    {
        try
        {
            var sessions = await _sessionRepository.GetAllAsync(decryptOptions: false);
            var items = sessions.Select(s => new CommandPaletteItem
            {
                Title = s.Name,
                Subtitle = $"{s.Protocol} • {s.Host}",
                IconKey = s.IconKey ?? IconRegistry.GetProtocolIconKey(s.Protocol),
                Command = new AsyncRelayCommand(async () =>
                {
                    await ConnectSidebarSessionAsync(s.Id);
                    _commandPalette.IsVisible = false;
                })
            });

            _commandPalette.Initialize(items);
            _commandPalette.IsVisible = true;
        }
        catch (Exception ex)
        {
            _toastService.Error(LocalizationManager.Format("Msg_PaletteError", ex.Message));
        }
    }

    private async Task EditSessionAsync(object? parameter)
    {
        if (parameter is not SessionTreeNodeViewModel node)
        {
            return;
        }

        try
        {
            var session = await _sessionRepository.GetByIdAsync(node.SessionId);
            if (session == null)
            {
                _toastService.Warning(LocalizationManager.GetString("Msg_SessionNotFound", "Session introuvable."));
                return;
            }

            var vm = _newSessionFactory();
            vm.LoadForEdit(session.Id, session.Name, session.Host, session.Port,
                           session.Protocol, session.CredentialId, session.UseLegacyMode,
                           session.Options, session.IconKey);
            vm.EditSaved += HandleEditSavedAsync;

            _eventAggregator.Publish(new ShowEditSessionMessage(vm));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load session for edit");
        }
    }

    private async Task HandleEditSavedAsync(SessionEditRequest request)
    {
        try
        {
            var session = await _sessionRepository.GetByIdAsync(request.SessionId);
            if (session == null)
            {
                return;
            }

            session = session.WithDetails(request.SessionName, request.Host, request.Port,
                                           request.CredentialId, request.IconKey,
                                           request.UseLegacyMode, request.Options);
            await _sessionRepository.SaveAsync(session);

            // Also update any open tabs that represent this session
            foreach (var tab in _tabManager.Sessions)
            {
                if (tab.Session != null && tab.Session.Id == session.Id)
                {
                    tab.UpdateSession(session);
                    tab.Title = session.Name;
                }
            }

            await _sidebar.InitializeAsync();
            _tabManager.UpdateSidebarActiveSessions();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save session edit");
            _toastService.Error(LocalizationManager.Format("Msg_SessionSaveFailed", ex.Message));
        }
    }
}
