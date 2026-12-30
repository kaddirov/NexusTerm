using System.Collections.ObjectModel;
using System.Windows.Input;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.UseCases;
using NexusTerm.Domain.Enums;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// ViewModel for the Credential Manager view. Manages credential list, filtering, and CRUD operations.
/// </summary>
public sealed class CredentialManagerViewModel : ViewModelBase
{
    private readonly GetCredentialForProtocolUseCase _getCredentialUseCase;
    private readonly DeleteCredentialUseCase _deleteCredentialUseCase;
    private readonly Func<AddCredentialViewModel> _addCredentialFactory;
    private readonly GetCredentialPlaintextPasswordUseCase _getPasswordUseCase;
    private readonly IEventAggregator _eventAggregator;

    private ObservableCollection<CredentialItemViewModel> _credentials = new();
    private List<CredentialItemViewModel> _allLoadedCredentials = new(); // Cache for local filtering
    private CredentialItemViewModel? _selectedCredential;
    private ProtocolFilterItem? _selectedProtocolFilterItem;
    private string _searchText = string.Empty;
    private bool _isLoading;
    private string _statusMessage = "Ready";

    public CredentialManagerViewModel(
        GetCredentialForProtocolUseCase getCredentialUseCase,
        DeleteCredentialUseCase deleteCredentialUseCase,
        Func<AddCredentialViewModel> addCredentialFactory,
        GetCredentialPlaintextPasswordUseCase getPasswordUseCase,
        IEventAggregator eventAggregator)
    {
        _getCredentialUseCase = getCredentialUseCase ?? throw new ArgumentNullException(nameof(getCredentialUseCase));
        _deleteCredentialUseCase = deleteCredentialUseCase ?? throw new ArgumentNullException(nameof(deleteCredentialUseCase));
        _addCredentialFactory = addCredentialFactory ?? throw new ArgumentNullException(nameof(addCredentialFactory));
        _getPasswordUseCase = getPasswordUseCase ?? throw new ArgumentNullException(nameof(getPasswordUseCase));
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));

        // Commands
        RefreshCommand = new AsyncRelayCommand(LoadCredentialsAsync);
        AddCredentialCommand = new RelayCommand(OpenAddCredentialDialog);
        EditCredentialCommand = new AsyncRelayCommand(OpenEditCredentialDialogAsync, () => SelectedCredential != null);
        DeleteCredentialCommand = new AsyncRelayCommand(DeleteSelectedCredentialAsync, () => SelectedCredential != null);
        ConnectCommand = new RelayCommand(ConnectSelectedCredential, _ => SelectedCredential != null);
        ToggleAllPasswordsVisibilityCommand = new RelayCommand(ToggleAllPasswordsVisibility);

        // Protocol filter options
        ProtocolFilterOptions = new ObservableCollection<ProtocolFilterItem>
        {
            new ProtocolFilterItem(Services.LocalizationManager.GetString("Cred_AllProtocols", "Tous les protocoles"), ProtocolType.None),
            new ProtocolFilterItem("SSH", ProtocolType.SSH),
            new ProtocolFilterItem("RDP", ProtocolType.RDP)
        };
        _selectedProtocolFilterItem = ProtocolFilterOptions[0];
    }

    // ─────────────────────────────────────────────────────────────────
    // Properties
    // ─────────────────────────────────────────────────────────────────

    public ObservableCollection<CredentialItemViewModel> Credentials
    {
        get => _credentials;
        set => SetProperty(ref _credentials, value);
    }

    public CredentialItemViewModel? SelectedCredential
    {
        get => _selectedCredential;
        set
        {
            if (SetProperty(ref _selectedCredential, value))
            {
                // Dispatch asynchronously to avoid blocking the UI thread during row selection
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => RelayCommand.RaiseCanExecuteChanged()));
            }
        }
    }

    public ProtocolFilterItem? SelectedProtocolFilterItem
    {
        get => _selectedProtocolFilterItem;
        set
        {
            if (SetProperty(ref _selectedProtocolFilterItem, value))
            {
                _ = LoadCredentialsAsync();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public ObservableCollection<ProtocolFilterItem> ProtocolFilterOptions { get; }

    // ─────────────────────────────────────────────────────────────────
    // Commands
    // ─────────────────────────────────────────────────────────────────

    public ICommand RefreshCommand { get; }
    public ICommand AddCredentialCommand { get; }
    public ICommand EditCredentialCommand { get; }
    public ICommand DeleteCredentialCommand { get; }
    public ICommand ConnectCommand { get; }
    public ICommand ToggleAllPasswordsVisibilityCommand { get; }

    public event Action<CredentialSummaryDto>? ConnectRequested;

    // ─────────────────────────────────────────────────────────────────
    // Command Implementations
    // ─────────────────────────────────────────────────────────────────

    public async Task LoadCredentialsAsync()
    {
        IsLoading = true;
        StatusMessage = "Loading credentials...";

        try
        {
            var results = new List<CredentialSummaryDto>();
            var protocol = SelectedProtocolFilterItem?.Protocol ?? ProtocolType.None;

            if (protocol == ProtocolType.None)
            {
                results = (await _getCredentialUseCase.ExecuteAsync(ProtocolType.None)).ToList();
            }
            else
            {
                results = (await _getCredentialUseCase.ExecuteAsync(protocol)).ToList();
            }

            _allLoadedCredentials = results.Select(r => new CredentialItemViewModel(r, _getPasswordUseCase)).ToList();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyFilter()
    {
        var filtered = _allLoadedCredentials.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            filtered = filtered.Where(c =>
                (c.Name != null && c.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase)) ||
                (c.Username != null && c.Username.Contains(SearchText, StringComparison.OrdinalIgnoreCase)));
        }

        Credentials = new ObservableCollection<CredentialItemViewModel>(filtered);
        StatusMessage = Services.LocalizationManager.Format("Cred_StatusLoaded", Credentials.Count);
    }

    private void OpenAddCredentialDialog(object? parameter)
    {
        var addVm = _addCredentialFactory();
        addVm.CredentialSaved += async () => await LoadCredentialsAsync();
        _eventAggregator.Publish(new ShowAddCredentialMessage(addVm));
    }

    private async Task OpenEditCredentialDialogAsync()
    {
        if (SelectedCredential == null)
        {
            return;
        }

        var addVm = _addCredentialFactory();
        await addVm.InitializeForEditAsync(SelectedCredential.Model);
        addVm.CredentialSaved += async () => await LoadCredentialsAsync();
        _eventAggregator.Publish(new ShowAddCredentialMessage(addVm));
    }

    private async Task DeleteSelectedCredentialAsync()
    {
        if (SelectedCredential == null)
        {
            return;
        }

        try
        {
            StatusMessage = $"Deleting '{SelectedCredential.Name}'...";
            await _deleteCredentialUseCase.ExecuteAsync(SelectedCredential.Id);
            StatusMessage = $"Credential '{SelectedCredential.Name}' deleted";
            await LoadCredentialsAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error deleting: {ex.Message}";
        }
    }

    private void ConnectSelectedCredential(object? parameter)
    {
        if (SelectedCredential != null)
        {
            ConnectRequested?.Invoke(SelectedCredential.Model);
        }
    }

    private bool _areAllPasswordsVisible;
    private void ToggleAllPasswordsVisibility(object? parameter)
    {
        _areAllPasswordsVisible = !_areAllPasswordsVisible;
        foreach (var cred in Credentials)
        {
            cred.IsPasswordVisible = _areAllPasswordsVisible;
        }
    }
}

/// <summary>
/// Represents a protocol filter option for the ComboBox.
/// </summary>
public sealed class ProtocolFilterItem
{
    public string DisplayName { get; }
    public ProtocolType Protocol { get; }

    public ProtocolFilterItem(string displayName, ProtocolType protocol)
    {
        DisplayName = displayName;
        Protocol = protocol;
    }

    public override string ToString() => DisplayName;
}
