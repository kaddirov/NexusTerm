using System.Collections.ObjectModel;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;
using NexusTerm.Domain.Security;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// Manages the bottom command bar, multi-execution broadcast, OS-profile-scoped MRU command history,
/// and IntelliSense autocomplete suggestions.
/// Extracted from <see cref="TabManagerViewModel"/> for single responsibility.
/// </summary>
public sealed class CommandBarViewModel : ViewModelBase
{
    private readonly ICommandHistoryRepository _commandHistoryRepository;
    private readonly ICommandLibraryService? _commandLibraryService;
    private readonly Dictionary<string, List<string>> _historyByProfile;
    private readonly Func<SessionEntryViewModel?> _getSelectedSession;
    private readonly Func<string, int> _broadcastInput;
    private readonly Action _onTargetCountChanged;

    private bool _suppressSuggestionsUpdate;
    private bool _isCommandBarOpen;
    private bool _isBroadcastEnabled;
    private string _broadcastCommandText = string.Empty;
    private string _broadcastStatusText = string.Empty;
    private int _selectedSuggestionIndex = -1;
    private bool _isSuggestionsOpen;

    private static readonly (string Command, string Category)[] DefaultCategorizedCommands =
    [
        // Generic Linux / Système & Monitoring
        ("ls -la", "Système & Monitoring"),
        ("df -h", "Système & Monitoring"),
        ("free -m", "Système & Monitoring"),
        ("uptime", "Système & Monitoring"),
        ("uname -a", "Système & Monitoring"),
        ("cat /etc/os-release", "Système & Monitoring"),
        ("ip addr", "Réseau & Connectivité"),
        ("ss -tulpn", "Réseau & Connectivité"),
        ("systemctl status", "Services & Logs"),
        ("journalctl -xe", "Services & Logs"),
        ("tail -f /var/log/syslog", "Services & Logs"),
        ("docker ps", "Docker & Conteneurs"),

        // Debian / Ubuntu (APT)
        ("sudo apt update && sudo apt upgrade -y", "Paquets (Debian / Ubuntu - APT)"),
        ("sudo apt install -y ", "Paquets (Debian / Ubuntu - APT)"),
        ("apt list --upgradable", "Paquets (Debian / Ubuntu - APT)"),

        // RHEL / Fedora (DNF)
        ("sudo dnf check-update", "Paquets (RHEL / Fedora - DNF)"),
        ("sudo dnf upgrade -y", "Paquets (RHEL / Fedora - DNF)"),
        ("sudo dnf install -y ", "Paquets (RHEL / Fedora - DNF)"),

        // Cisco IOS
        ("show running-config", "Réseau (Cisco IOS)"),
        ("show ip interface brief", "Réseau (Cisco IOS)"),
        ("show vlan brief", "Réseau (Cisco IOS)"),

        // Huawei VRP
        ("display current-configuration", "Réseau (Huawei VRP)"),
        ("display ip interface brief", "Réseau (Huawei VRP)"),
        ("display vlan", "Réseau (Huawei VRP)"),

        // MikroTik RouterOS
        ("/ip address print", "Réseau (MikroTik)"),
        ("/interface print", "Réseau (MikroTik)"),
        ("/ip route print", "Réseau (MikroTik)"),
    ];

    /// <summary>Initializes a new instance of <see cref="CommandBarViewModel"/>.</summary>
    public CommandBarViewModel(
        ICommandHistoryRepository commandHistoryRepository,
        Func<SessionEntryViewModel?> getSelectedSession,
        Func<string, int> broadcastInput,
        Action onTargetCountChanged,
        ICommandLibraryService? commandLibraryService = null)
    {
        _commandHistoryRepository = commandHistoryRepository;
        _commandLibraryService = commandLibraryService;
        _getSelectedSession = getSelectedSession;
        _broadcastInput = broadcastInput;
        _onTargetCountChanged = onTargetCountChanged;
        _historyByProfile = _commandHistoryRepository.Load();

        ToggleBroadcastCommand = new RelayCommand(() =>
        {
            IsBroadcastEnabled = !IsBroadcastEnabled;
            if (IsBroadcastEnabled)
            {
                IsCommandBarOpen = false;
            }
            else
            {
                ClearSuggestions();
            }
        });

        ToggleCommandBarCommand = new RelayCommand(() =>
        {
            IsCommandBarOpen = !IsCommandBarOpen;
            if (!IsCommandBarOpen && !IsBroadcastEnabled)
            {
                ClearSuggestions();
            }
        });

        SendBroadcastCommand = new RelayCommand(SendBroadcast);
        ApplySuggestionCommand = new RelayCommand(ApplySuggestion);
        MoveSuggestionUpCommand = new RelayCommand(MoveSuggestionUp);
        MoveSuggestionDownCommand = new RelayCommand(MoveSuggestionDown);
        AcceptSelectedSuggestionCommand = new RelayCommand(AcceptSelectedSuggestion);
        DismissSuggestionsCommand = new RelayCommand(DismissSuggestions);
    }

    /// <summary>Gets the autocomplete suggestions for the command bar (legacy string collection).</summary>
    public ObservableCollection<string> CommandSuggestions { get; } = new();

    /// <summary>Gets the detailed IntelliSense-style autocomplete suggestions for the command bar.</summary>
    public ObservableCollection<CommandSuggestion> Suggestions { get; } = new();

    /// <summary>Gets or sets the currently highlighted index in <see cref="Suggestions"/>.</summary>
    public int SelectedSuggestionIndex
    {
        get => _selectedSuggestionIndex;
        set => SetProperty(ref _selectedSuggestionIndex, value);
    }

    /// <summary>Gets or sets whether the IntelliSense suggestions popup is open.</summary>
    public bool IsSuggestionsOpen
    {
        get => _isSuggestionsOpen;
        set => SetProperty(ref _isSuggestionsOpen, value);
    }

    /// <summary>Gets or sets whether the single-session command/autocomplete bar is open.</summary>
    public bool IsCommandBarOpen
    {
        get => _isCommandBarOpen;
        set
        {
            if (SetProperty(ref _isCommandBarOpen, value))
            {
                OnPropertyChanged(nameof(IsCommandBarVisible));
            }
        }
    }

    /// <summary>Gets whether the bottom command bar is visible (either Cmd autocomplete or Multi-Exec).</summary>
    public bool IsCommandBarVisible => IsCommandBarOpen || IsBroadcastEnabled;

    /// <summary>Gets or sets whether broadcast (multi-execution) mode is active.</summary>
    public bool IsBroadcastEnabled
    {
        get => _isBroadcastEnabled;
        set
        {
            if (SetProperty(ref _isBroadcastEnabled, value))
            {
                if (!value)
                {
                    BroadcastStatusText = string.Empty;
                    if (!IsCommandBarOpen)
                    {
                        ClearSuggestions();
                    }
                }
                OnPropertyChanged(nameof(IsCommandBarVisible));
                _onTargetCountChanged();
            }
        }
    }

    /// <summary>Gets or sets the command text typed in the command / broadcast bar.</summary>
    public string BroadcastCommandText
    {
        get => _broadcastCommandText;
        set
        {
            if (SetProperty(ref _broadcastCommandText, value) && !_suppressSuggestionsUpdate)
            {
                UpdateCommandSuggestions();
            }
        }
    }

    /// <summary>Gets or sets the feedback status text shown next to the command bar.</summary>
    public string BroadcastStatusText
    {
        get => _broadcastStatusText;
        set => SetProperty(ref _broadcastStatusText, value);
    }

    public ICommand ToggleBroadcastCommand { get; }
    public ICommand ToggleCommandBarCommand { get; }
    public ICommand SendBroadcastCommand { get; }
    public ICommand ApplySuggestionCommand { get; }
    public ICommand MoveSuggestionUpCommand { get; }
    public ICommand MoveSuggestionDownCommand { get; }
    public ICommand AcceptSelectedSuggestionCommand { get; }
    public ICommand DismissSuggestionsCommand { get; }

    /// <summary>Records a command into the OS-profile-specific MRU history and persists it to disk.</summary>
    public void RecordTerminalCommand(string? remoteDist, string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        string osProfile = CommandHistoryHelper.ResolveOsProfile(remoteDist);
        string trimmed = command.Trim();
        if (GetLibraryCommands().Any(c => string.Equals(c.Command.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        if (!_historyByProfile.TryGetValue(osProfile, out var profileHistory))
        {
            profileHistory = new List<string>();
            _historyByProfile[osProfile] = profileHistory;
        }

        string? previousTop = profileHistory.Count > 0 ? profileHistory[0] : null;
        int previousCount = profileHistory.Count;

        CommandHistoryHelper.RecordCommand(profileHistory, command);

        if (profileHistory.Count != previousCount ||
            (profileHistory.Count > 0 && !string.Equals(profileHistory[0], previousTop, StringComparison.Ordinal)))
        {
            _commandHistoryRepository.Save(_historyByProfile);
        }
    }

    /// <summary>Gets a snapshot of all learned commands grouped by OS profile.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> GetHistorySnapshot()
    {
        var snapshot = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (profile, list) in _historyByProfile)
        {
            snapshot[profile] = list.ToList();
        }
        return snapshot;
    }

    /// <summary>Updates an existing command in the specified OS profile history and persists to disk.</summary>
    public bool UpdateHistoryCommand(string osProfile, string oldCommand, string newCommand)
    {
        string trimmed = (newCommand ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed) ||
            SecretRedactor.Redact(trimmed).Contains("[REDACTED]", StringComparison.Ordinal))
        {
            return false;
        }

        if (!_historyByProfile.TryGetValue(osProfile, out var list))
        {
            return false;
        }

        int index = list.FindIndex(c => string.Equals(c, oldCommand, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        list.RemoveAt(index);
        CommandHistoryHelper.RecordCommand(list, trimmed);
        _commandHistoryRepository.Save(_historyByProfile);
        UpdateCommandSuggestions();
        return true;
    }

    /// <summary>Removes a command from the specified OS profile history and persists to disk.</summary>
    public bool RemoveHistoryCommand(string osProfile, string command)
    {
        if (!_historyByProfile.TryGetValue(osProfile, out var list))
        {
            return false;
        }

        int index = list.FindIndex(c => string.Equals(c, command, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        list.RemoveAt(index);
        if (list.Count == 0)
        {
            _historyByProfile.Remove(osProfile);
        }

        _commandHistoryRepository.Save(_historyByProfile);
        UpdateCommandSuggestions();
        return true;
    }

    /// <summary>Clears learned command history for one OS profile (or all if null/empty) and persists to disk.</summary>
    public void ClearHistory(string? osProfile = null)
    {
        if (string.IsNullOrWhiteSpace(osProfile))
        {
            _historyByProfile.Clear();
        }
        else
        {
            _historyByProfile.Remove(osProfile);
        }

        _commandHistoryRepository.Save(_historyByProfile);
        UpdateCommandSuggestions();
    }

    /// <summary>Refreshes suggestions for the currently selected session.</summary>
    public void UpdateCommandSuggestions()
    {
        Suggestions.Clear();
        CommandSuggestions.Clear();
        if (!IsCommandBarVisible || string.IsNullOrWhiteSpace(BroadcastCommandText))
        {
            SelectedSuggestionIndex = -1;
            IsSuggestionsOpen = false;
            return;
        }

        string osProfile = CommandHistoryHelper.ResolveOsProfile(_getSelectedSession()?.RemoteDist);
        IReadOnlyList<string> profileHistory = _historyByProfile.TryGetValue(osProfile, out var list)
            ? list
            : Array.Empty<string>();

        foreach (var suggestion in CommandHistoryHelper.SuggestDetailed(
            BroadcastCommandText,
            profileHistory,
            GetLibraryCommands(),
            osProfile))
        {
            Suggestions.Add(suggestion);
            CommandSuggestions.Add(suggestion.Command);
        }

        SelectedSuggestionIndex = Suggestions.Count > 0 ? 0 : -1;
        IsSuggestionsOpen = Suggestions.Count > 0;
    }

    private void SendBroadcast()
    {
        var command = BroadcastCommandText.Trim();
        if (string.IsNullOrEmpty(command))
        {
            return;
        }

        var selected = _getSelectedSession();
        RecordTerminalCommand(selected?.RemoteDist, command);
        ClearSuggestions();

        if (IsBroadcastEnabled)
        {
            int count = _broadcastInput(command + "\r");
            if (count > 0)
            {
                BroadcastStatusText = $"Envoyé à {count} session(s)";
                BroadcastCommandText = string.Empty;
            }
            else
            {
                BroadcastStatusText = "Aucune session active";
            }
        }
        else if (selected is { Protocol: not NexusTerm.Domain.Enums.ProtocolType.None, Host: { IsNativeTerminal: true } host })
        {
            host.SendInput(command + "\r");
            BroadcastStatusText = $"Envoyé à {selected.Title}";
            BroadcastCommandText = string.Empty;
        }
        else
        {
            BroadcastStatusText = "Aucune session active";
        }

        _onTargetCountChanged();
    }

    private void ApplySuggestion(object? param)
    {
        string? command = param switch
        {
            CommandSuggestion suggestion => suggestion.Command,
            string text => text,
            _ => null
        };

        if (string.IsNullOrEmpty(command))
        {
            return;
        }

        _suppressSuggestionsUpdate = true;
        try
        {
            BroadcastCommandText = command;
        }
        finally
        {
            _suppressSuggestionsUpdate = false;
        }

        ClearSuggestions();
    }

    private void MoveSuggestionUp()
    {
        if (Suggestions.Count == 0)
        {
            return;
        }

        SelectedSuggestionIndex = SelectedSuggestionIndex <= 0
            ? Suggestions.Count - 1
            : SelectedSuggestionIndex - 1;
        IsSuggestionsOpen = true;
    }

    private void MoveSuggestionDown()
    {
        if (Suggestions.Count == 0)
        {
            return;
        }

        SelectedSuggestionIndex = SelectedSuggestionIndex < 0 || SelectedSuggestionIndex >= Suggestions.Count - 1
            ? 0
            : SelectedSuggestionIndex + 1;
        IsSuggestionsOpen = true;
    }

    private void AcceptSelectedSuggestion()
    {
        if (Suggestions.Count == 0)
        {
            return;
        }

        int index = SelectedSuggestionIndex >= 0 && SelectedSuggestionIndex < Suggestions.Count
            ? SelectedSuggestionIndex
            : 0;
        ApplySuggestion(Suggestions[index]);
    }

    private void DismissSuggestions()
    {
        IsSuggestionsOpen = false;
        SelectedSuggestionIndex = -1;
    }

    private void ClearSuggestions()
    {
        Suggestions.Clear();
        CommandSuggestions.Clear();
        SelectedSuggestionIndex = -1;
        IsSuggestionsOpen = false;
    }

    private IReadOnlyList<(string Command, string Category)> GetLibraryCommands()
    {
        try
        {
            var commands = _commandLibraryService?.GetAllCommands();
            if (commands is { Count: > 0 })
            {
                var result = new List<(string Command, string Category)>(commands.Count);
                foreach (var snippet in commands)
                {
                    if (!string.IsNullOrWhiteSpace(snippet.CommandText))
                    {
                        result.Add((snippet.CommandText, snippet.Category));
                    }
                }

                if (result.Count > 0)
                {
                    return result;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to read command library: {ex.Message}");
        }

        return DefaultCategorizedCommands;
    }
}
