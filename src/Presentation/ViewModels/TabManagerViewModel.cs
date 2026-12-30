using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using NexusTerm.Domain.Common;
using NexusTerm.Domain.Models;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// Manages the open session tab collection and the sidebar panel tab-switching state.
/// Extracted from <see cref="MainWindowViewModel"/> to give it a single, focused responsibility.
/// </summary>
public sealed class TabManagerViewModel : ViewModelBase
{
    private readonly SidebarViewModel _sidebar;
    private readonly NexusTerm.Application.Interfaces.ISettingsRepository _settingsRepository;
    private readonly NexusTerm.Application.Interfaces.IDialogService _dialogService;
    private readonly NexusTerm.Application.Interfaces.ILocalizationService _localizationService;

    private ObservableCollection<SessionEntryViewModel> _sessions = new();
    private SessionEntryViewModel? _selectedSession;
    private bool _isSessionsTabActive = true;
    private bool _isSftpTabActive;
    private bool _isOutilsTabActive;

    /// <summary>
    /// Initializes a new instance of <see cref="TabManagerViewModel"/>.
    /// </summary>
    /// <param name="sidebar">The sidebar view model used to sync session selection and active-session indicators.</param>
    /// <param name="settingsRepository">The settings repository to load user configurations.</param>
    /// <param name="dialogService">The dialog service for user confirmations.</param>
    /// <param name="localizationService">The localization service for translated messages.</param>
    public TabManagerViewModel(
        SidebarViewModel sidebar,
        NexusTerm.Application.Interfaces.ISettingsRepository settingsRepository,
        NexusTerm.Application.Interfaces.IDialogService dialogService,
        NexusTerm.Application.Interfaces.ILocalizationService localizationService,
        NexusTerm.Application.Interfaces.ICommandHistoryRepository commandHistoryRepository,
        NexusTerm.Application.Interfaces.ICommandLibraryService? commandLibraryService = null)
    {
        _sidebar = sidebar;
        _settingsRepository = settingsRepository;
        _dialogService = dialogService;
        _localizationService = localizationService;

        CommandBar = new CommandBarViewModel(
            commandHistoryRepository,
            () => SelectedSession,
            command => BroadcastInput(command),
            () => OnPropertyChanged(nameof(BroadcastTargetCount)),
            commandLibraryService);
        CommandBar.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CommandBarViewModel.IsCommandBarOpen)
                or nameof(CommandBarViewModel.IsCommandBarVisible)
                or nameof(CommandBarViewModel.IsBroadcastEnabled)
                or nameof(CommandBarViewModel.BroadcastCommandText)
                or nameof(CommandBarViewModel.BroadcastStatusText)
                or nameof(CommandBarViewModel.SelectedSuggestionIndex)
                or nameof(CommandBarViewModel.IsSuggestionsOpen))
            {
                OnPropertyChanged(e.PropertyName);
            }
        };

        ToggleBroadcastCommand = CommandBar.ToggleBroadcastCommand;
        ToggleCommandBarCommand = CommandBar.ToggleCommandBarCommand;
        CloseCommandBarCommand = new RelayCommand(() =>
        {
            CommandBar.IsCommandBarOpen = false;
            CommandBar.IsBroadcastEnabled = false;
            CommandBar.BroadcastStatusText = string.Empty;
            CommandBar.DismissSuggestionsCommand.Execute(null);
        });
        SendBroadcastCommand = CommandBar.SendBroadcastCommand;
        ApplySuggestionCommand = CommandBar.ApplySuggestionCommand;
        MoveSuggestionUpCommand = CommandBar.MoveSuggestionUpCommand;
        MoveSuggestionDownCommand = CommandBar.MoveSuggestionDownCommand;
        AcceptSelectedSuggestionCommand = CommandBar.AcceptSelectedSuggestionCommand;
        DismissSuggestionsCommand = CommandBar.DismissSuggestionsCommand;
        SetSplitModeCommand = new RelayCommand(param =>
        {
            if (param is Controls.TabSplitMode mode)
            {
                SplitMode = mode;
            }
            else if (param is string text && Enum.TryParse<Controls.TabSplitMode>(text, ignoreCase: true, out var parsed))
            {
                SplitMode = parsed;
            }
        });

        // Subscribe/unsubscribe PropertyChanged on sessions as they enter and leave the collection.
        _sessions.CollectionChanged += (_, e) =>
        {
            if (e.OldItems != null)
            {
                foreach (SessionEntryViewModel item in e.OldItems)
                {
                    item.PropertyChanged -= OnSessionPropertyChanged;
                }
            }

            if (e.NewItems != null)
            {
                foreach (SessionEntryViewModel item in e.NewItems)
                {
                    item.PropertyChanged += OnSessionPropertyChanged;
                }
            }

            UpdateSidebarActiveSessions();
            OnPropertyChanged(nameof(BroadcastTargetCount));
        };
    }

    // ─────────────────────────────────────────────────────────────────
    // Events
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Raised after a session VM is removed from the tab strip but before its
    /// <see cref="SessionEntryViewModel.Dispose"/> is called. Consumers (e.g. ConnectionViewModel)
    /// use this to unsubscribe their own handlers.
    /// </summary>
    public event Action<SessionEntryViewModel>? SessionRemoved;

    /// <summary>Raised when a session's in-terminal search shortcut is triggered.</summary>
    public event Action<SessionEntryViewModel>? SearchRequested;
    public event Action<SessionEntryViewModel>? ExportRequested;

    // ─────────────────────────────────────────────────────────────────
    // Properties
    // ─────────────────────────────────────────────────────────────────

    /// <summary>Gets the collection of open session tabs (includes the permanent Home tab).</summary>
    public ObservableCollection<SessionEntryViewModel> Sessions
    {
        get => _sessions;
        set => SetProperty(ref _sessions, value);
    }

    /// <summary>Gets or sets the currently active session tab.</summary>
    public SessionEntryViewModel? SelectedSession
    {
        get => _selectedSession;
        set
        {
            if (SetProperty(ref _selectedSession, value))
            {
                if (_selectedSession?.SessionId.HasValue == true)
                {
                    _sidebar.SelectSession(_selectedSession.SessionId.Value);
                }

                // If the newly selected tab has no SFTP support, collapse the SFTP panel.
                if (_selectedSession?.SftpBrowser == null && IsSftpTabActive)
                {
                    IsSftpTabActive = false;
                    IsSessionsTabActive = true;
                }

                UpdateCommandSuggestions();
            }
        }
    }

    /// <summary>Gets or sets whether the Sessions tree panel is visible in the sidebar.</summary>
    public bool IsSessionsTabActive
    {
        get => _isSessionsTabActive;
        set
        {
            if (value)
            {
                if (SetProperty(ref _isSessionsTabActive, true))
                {
                    IsSftpTabActive = false;
                    IsOutilsTabActive = false;
                }
            }
            else
            {
                SetProperty(ref _isSessionsTabActive, false);
            }
        }
    }

    /// <summary>Gets or sets whether the SFTP browser panel is visible in the sidebar.</summary>
    public bool IsSftpTabActive
    {
        get => _isSftpTabActive;
        set
        {
            if (value)
            {
                if (SetProperty(ref _isSftpTabActive, true))
                {
                    IsSessionsTabActive = false;
                    IsOutilsTabActive = false;
                }
            }
            else
            {
                SetProperty(ref _isSftpTabActive, false);
            }
        }
    }

    /// <summary>Gets or sets whether the Outils panel is visible in the sidebar.</summary>
    public bool IsOutilsTabActive
    {
        get => _isOutilsTabActive;
        set
        {
            if (value)
            {
                if (SetProperty(ref _isOutilsTabActive, true))
                {
                    IsSessionsTabActive = false;
                    IsSftpTabActive = false;
                }
            }
            else
            {
                SetProperty(ref _isOutilsTabActive, false);
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Public Methods
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Adds a session entry to the tab strip and subscribes to its lifecycle events.
    /// </summary>
    /// <param name="vm">The session entry view model to add.</param>
    public void AddSession(SessionEntryViewModel vm)
    {
        vm.CloseRequested += RemoveSession;
        vm.SearchRequested += OnSearchRequested;
        vm.ExportRequested += OnExportRequested;
        Sessions.Add(vm);
    }

    /// <summary>
    /// Returns the set of <see cref="Guid"/> for sessions that are currently open and not disconnected.
    /// </summary>
    /// <returns>A hash set of active session IDs.</returns>
    public System.Collections.Generic.HashSet<Guid> GetActiveSessionIds()
    {
        var ids = new System.Collections.Generic.HashSet<Guid>();
        foreach (var s in _sessions)
        {
            if (!s.IsDisconnected && s.SessionId.HasValue)
            {
                ids.Add(s.SessionId.Value);
            }
        }

        return ids;
    }

    /// <summary>Refreshes the active-session dot indicators on all sidebar tree nodes.</summary>
    public void UpdateSidebarActiveSessions()
    {
        _sidebar.UpdateActiveSessions(GetActiveSessionIds());
    }

    /// <summary>
    /// Selects the next tab in the session tab collection (wraps around).
    /// </summary>
    public void NextTab()
    {
        if (_sessions.Count <= 1)
        {
            return;
        }

        int currentIndex = _selectedSession != null ? _sessions.IndexOf(_selectedSession) : -1;
        int nextIndex = (currentIndex + 1) % _sessions.Count;
        SelectedSession = _sessions[nextIndex];
    }

    /// <summary>
    /// Selects the previous tab in the session tab collection (wraps around).
    /// </summary>
    public void PreviousTab()
    {
        if (_sessions.Count <= 1)
        {
            return;
        }

        int currentIndex = _selectedSession != null ? _sessions.IndexOf(_selectedSession) : 0;
        int prevIndex = (currentIndex - 1 + _sessions.Count) % _sessions.Count;
        SelectedSession = _sessions[prevIndex];
    }

    /// <summary>
    /// Closes all session tabs except the specified one (and keeps the Home tab).
    /// </summary>
    public void CloseOtherTabs(SessionEntryViewModel targetTab)
    {
        var toRemove = _sessions
            .Where(s => s != targetTab && s.Protocol != NexusTerm.Domain.Enums.ProtocolType.None)
            .ToList();

        foreach (var s in toRemove)
        {
            RemoveSession(s);
        }
    }

    /// <summary>
    /// Closes all open session tabs except the permanent Home tab.
    /// </summary>
    public void CloseAllTabs()
    {
        var toRemove = _sessions
            .Where(s => s.Protocol != NexusTerm.Domain.Enums.ProtocolType.None)
            .ToList();

        foreach (var s in toRemove)
        {
            RemoveSession(s);
        }
    }

    /// <summary>Gets the extracted command bar and autocomplete view model.</summary>
    public CommandBarViewModel CommandBar { get; }

    /// <summary>Gets or sets whether the single-session command/autocomplete bar is open.</summary>
    public bool IsCommandBarOpen
    {
        get => CommandBar.IsCommandBarOpen;
        set => CommandBar.IsCommandBarOpen = value;
    }

    /// <summary>Gets whether the bottom command bar is visible (either Cmd autocomplete or Multi-Exec).</summary>
    public bool IsCommandBarVisible => CommandBar.IsCommandBarVisible;

    /// <summary>Gets the command that toggles the single-session command/autocomplete bar.</summary>
    public ICommand ToggleCommandBarCommand { get; }

    /// <summary>Gets the command that closes the bottom command bar (disabling Multi-Exec if active).</summary>
    public ICommand CloseCommandBarCommand { get; }

    /// <summary>Gets the autocomplete suggestions for the broadcast command bar (legacy string collection).</summary>
    public ObservableCollection<string> CommandSuggestions => CommandBar.CommandSuggestions;

    /// <summary>Gets the detailed IntelliSense-style autocomplete suggestions for the broadcast command bar.</summary>
    public ObservableCollection<CommandSuggestion> Suggestions => CommandBar.Suggestions;

    /// <summary>Gets or sets the currently highlighted index in <see cref="Suggestions"/>.</summary>
    public int SelectedSuggestionIndex
    {
        get => CommandBar.SelectedSuggestionIndex;
        set => CommandBar.SelectedSuggestionIndex = value;
    }

    /// <summary>Gets or sets whether the IntelliSense suggestions popup is open.</summary>
    public bool IsSuggestionsOpen
    {
        get => CommandBar.IsSuggestionsOpen;
        set => CommandBar.IsSuggestionsOpen = value;
    }

    /// <summary>
    /// Gets or sets whether input broadcasting (multi-exec) across all active terminal tabs is enabled.
    /// </summary>
    public bool IsBroadcastEnabled
    {
        get => CommandBar.IsBroadcastEnabled;
        set => CommandBar.IsBroadcastEnabled = value;
    }

    /// <summary>Gets or sets the command text entered in the broadcast command bar.</summary>
    public string BroadcastCommandText
    {
        get => CommandBar.BroadcastCommandText;
        set => CommandBar.BroadcastCommandText = value;
    }

    /// <summary>Gets the status feedback message from the last broadcast operation.</summary>
    public string BroadcastStatusText => CommandBar.BroadcastStatusText;

    /// <summary>Gets the number of active native terminal sessions that will receive broadcast input.</summary>
    public int BroadcastTargetCount =>
        _sessions.Count(s => s.Protocol != NexusTerm.Domain.Enums.ProtocolType.None
            && s.Host is { IsNativeTerminal: true });

    private Controls.TabSplitMode _splitMode = Controls.TabSplitMode.Single;

    /// <summary>Gets or sets the pane layout mode for open terminal tabs.</summary>
    public Controls.TabSplitMode SplitMode
    {
        get => _splitMode;
        set => SetProperty(ref _splitMode, value);
    }

    /// <summary>Gets the command that switches between Single, Horizontal, Vertical, and Grid split layouts.</summary>
    public ICommand SetSplitModeCommand { get; }

    /// <summary>Gets the command that toggles broadcast (multi-execution) mode.</summary>
    public ICommand ToggleBroadcastCommand { get; }

    /// <summary>Gets the command that sends <see cref="BroadcastCommandText"/> followed by carriage return to all active terminals.</summary>
    public ICommand SendBroadcastCommand { get; }

    /// <summary>Gets the command that applies a selected autocomplete suggestion (a <see cref="CommandSuggestion"/> or <see cref="string"/>) to <see cref="BroadcastCommandText"/>.</summary>
    public ICommand ApplySuggestionCommand { get; }

    /// <summary>Gets the command that moves the active IntelliSense selection up by one item.</summary>
    public ICommand MoveSuggestionUpCommand { get; }

    /// <summary>Gets the command that moves the active IntelliSense selection down by one item.</summary>
    public ICommand MoveSuggestionDownCommand { get; }

    /// <summary>Gets the command that accepts the currently highlighted IntelliSense suggestion.</summary>
    public ICommand AcceptSelectedSuggestionCommand { get; }

    /// <summary>Gets the command that dismisses the IntelliSense suggestions popup.</summary>
    public ICommand DismissSuggestionsCommand { get; }

    /// <summary>Records a command into the OS-profile-specific MRU history and persists it to disk.</summary>
    public void RecordTerminalCommand(string? remoteDist, string command)
        => CommandBar.RecordTerminalCommand(remoteDist, command);

    /// <summary>Gets a snapshot of all learned commands grouped by OS profile.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> GetHistorySnapshot()
        => CommandBar.GetHistorySnapshot();

    /// <summary>Updates an existing command in the specified OS profile history and persists to disk.</summary>
    public bool UpdateHistoryCommand(string osProfile, string oldCommand, string newCommand)
        => CommandBar.UpdateHistoryCommand(osProfile, oldCommand, newCommand);

    /// <summary>Deletes a single command from the specified OS profile history and persists to disk.</summary>
    public void DeleteHistoryCommand(string osProfile, string command)
        => CommandBar.RemoveHistoryCommand(osProfile, command);

    /// <summary>Clears all learned commands for the specified OS profile (or all profiles if null/empty).</summary>
    public void ClearHistoryProfile(string? osProfile)
        => CommandBar.ClearHistory(osProfile);

    /// <summary>
    /// Broadcasts the specified input text to all active native terminal sessions.
    /// </summary>
    /// <returns>The number of sessions that received the input.</returns>
    public int BroadcastInput(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return 0;
        }

        int sentCount = 0;
        foreach (var session in _sessions.Where(s => s.Protocol != NexusTerm.Domain.Enums.ProtocolType.None))
        {
            if (session.Host is { IsNativeTerminal: true } host)
            {
                host.SendInput(input);
                sentCount++;
            }
        }
        return sentCount;
    }

    // ─────────────────────────────────────────────────────────────────
    // Private Helpers
    // ─────────────────────────────────────────────────────────────────

    private async void RemoveSession(SessionEntryViewModel vm)
    {
        try
        {
            if (vm.Host != null && !vm.IsDisconnected)
            {
                bool confirm = _settingsRepository.LoadSettings()?.ConfirmTabClose ?? true;
                if (confirm)
                {
                    var title = _localizationService.GetString("Msg_ConfirmCloseTitle", "Confirmer la fermeture");
                    var message = _localizationService.Format("Msg_ConfirmCloseActiveSession", vm.Title);

                    bool confirmed = await _dialogService.ShowConfirmationAsync(title, message);
                    if (!confirmed)
                    {
                        return;
                    }
                }
            }

            Sessions.Remove(vm);
            vm.CloseRequested -= RemoveSession;
            vm.SearchRequested -= OnSearchRequested;
            vm.ExportRequested -= OnExportRequested;

            // Notify external subscribers (e.g. ConnectionViewModel) so they can clean up.
            SessionRemoved?.Invoke(vm);

            vm.Dispose();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"RemoveSession failed for '{vm.Title}': {ex.Message}");
        }
    }

    private void UpdateCommandSuggestions() => CommandBar.UpdateCommandSuggestions();

    private void OnSessionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionEntryViewModel.IsDisconnected))
        {
            UpdateSidebarActiveSessions();
            OnPropertyChanged(nameof(BroadcastTargetCount));
        }
        else if (e.PropertyName == nameof(SessionEntryViewModel.Host))
        {
            OnPropertyChanged(nameof(BroadcastTargetCount));
        }
        else if (e.PropertyName == nameof(SessionEntryViewModel.RemoteOsInfo) && sender == SelectedSession)
        {
            OnPropertyChanged(nameof(SelectedSession));
            UpdateCommandSuggestions();
        }
    }

    private void OnSearchRequested(SessionEntryViewModel vm)
    {
        SearchRequested?.Invoke(vm);
    }

    private void OnExportRequested(SessionEntryViewModel vm)
    {
        ExportRequested?.Invoke(vm);
    }
}
