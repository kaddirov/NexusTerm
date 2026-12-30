using System.Security;
using System.Windows.Input;
using NexusTerm.Application.UseCases;
using NexusTerm.Domain.Enums;
using NexusTerm.Presentation.Core;
using NexusTerm.Presentation.Services;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// ViewModel for the Add/Edit Credential dialog.
/// </summary>
public sealed class AddCredentialViewModel : ViewModelBase
{
    private readonly SaveCredentialUseCase _saveCredentialUseCase;
    private readonly GetCredentialPlaintextPasswordUseCase _getPasswordUseCase;

    private Guid? _id;
    private string _name = string.Empty;
    private string _username = string.Empty;
    private SecureString? _password;
    private bool _supportsSsh;
    private bool _supportsRdp;
    private string _errorMessage = string.Empty;
    private bool _isSaving;
    private string _selectedIconKey = "internal:connection";
    private string? _privateKeyPath;

    public AddCredentialViewModel(
        SaveCredentialUseCase saveCredentialUseCase,
        GetCredentialPlaintextPasswordUseCase getPasswordUseCase)
    {
        _saveCredentialUseCase = saveCredentialUseCase ?? throw new ArgumentNullException(nameof(saveCredentialUseCase));
        _getPasswordUseCase = getPasswordUseCase ?? throw new ArgumentNullException(nameof(getPasswordUseCase));

        SaveCommand = new AsyncRelayCommand(SaveAsync, CanSave);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(false));
        BrowsePrivateKeyCommand = new RelayCommand(ExecuteBrowsePrivateKey);
    }

    // ─────────────────────────────────────────────────────────────────
    // Properties
    // ─────────────────────────────────────────────────────────────────

    public Guid? Id
    {
        get => _id;
        set { SetProperty(ref _id, value); OnPropertyChanged(nameof(DialogTitle)); RelayCommand.RaiseCanExecuteChanged(); }
    }

    public string DialogTitle => Id.HasValue
        ? LocalizationManager.GetString("Dialog_EditCredentialTitle", "MODIFIER L'IDENTIFIANT")
        : LocalizationManager.GetString("Dialog_NewCredentialTitle", "NOUVEL IDENTIFIANT");

    public string Name
    {
        get => _name;
        set { SetProperty(ref _name, value); RelayCommand.RaiseCanExecuteChanged(); }
    }

    public string Username
    {
        get => _username;
        set { SetProperty(ref _username, value); RelayCommand.RaiseCanExecuteChanged(); }
    }

    public SecureString? Password
    {
        get => _password;
        set { SetProperty(ref _password, value); RelayCommand.RaiseCanExecuteChanged(); }
    }

    public bool SupportsSsh
    {
        get => _supportsSsh;
        set { SetProperty(ref _supportsSsh, value); RelayCommand.RaiseCanExecuteChanged(); }
    }

    public bool SupportsRdp
    {
        get => _supportsRdp;
        set { SetProperty(ref _supportsRdp, value); RelayCommand.RaiseCanExecuteChanged(); }
    }



    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public bool IsSaving
    {
        get => _isSaving;
        set => SetProperty(ref _isSaving, value);
    }

    public string SelectedIconKey
    {
        get => _selectedIconKey;
        set => SetProperty(ref _selectedIconKey, value);
    }

    public string? PrivateKeyPath
    {
        get => _privateKeyPath;
        set { SetProperty(ref _privateKeyPath, value); RelayCommand.RaiseCanExecuteChanged(); }
    }

    // ─────────────────────────────────────────────────────────────────
    // Commands & Events
    // ─────────────────────────────────────────────────────────────────

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand? ChangeIconCommand { get; set; } // Will be wired by the dialog to open picker
    public ICommand BrowsePrivateKeyCommand { get; }

    /// <summary>
    /// Raised when the dialog should close. True = saved, False = cancelled.
    /// </summary>
    public event Action<bool>? CloseRequested;

    /// <summary>
    /// Raised after a credential is saved so the parent can refresh.
    /// </summary>
    public event Action? CredentialSaved;

    /// <summary>
    /// Raised when a private key file browse is requested.
    /// </summary>
    public event Action<Action<string?>>? BrowsePrivateKeyRequested;

    // ─────────────────────────────────────────────────────────────────
    // Command Logic
    // ─────────────────────────────────────────────────────────────────

    private bool CanSave()
    {
        bool hasPasswordFields = (Password != null && Password.Length > 0) || Id.HasValue || !string.IsNullOrWhiteSpace(PrivateKeyPath);

        return !string.IsNullOrWhiteSpace(Name)
            && !string.IsNullOrWhiteSpace(Username)
            && hasPasswordFields
            && GetSelectedProtocols() != ProtocolType.None
            && !IsSaving;
    }

    private void ExecuteBrowsePrivateKey()
    {
        BrowsePrivateKeyRequested?.Invoke(path =>
        {
            if (path != null)
            {
                PrivateKeyPath = path;
            }
        });
    }

    public Guid? SavedCredentialId { get; private set; }

    private async Task SaveAsync()
    {
        IsSaving = true;
        ErrorMessage = string.Empty;

        try
        {
            var request = new SaveCredentialRequest
            {
                Id = this.Id,
                Name = Name.Trim(),
                Username = Username.Trim(),
                PlaintextPassword = Password ?? new SecureString(), // Ensure it's not null if we have PrivateKeyPath
                SupportedProtocols = GetSelectedProtocols(),
                IconKey = SelectedIconKey,
                PrivateKeyPath = PrivateKeyPath
            };

            SavedCredentialId = await _saveCredentialUseCase.ExecuteAsync(request);
            CredentialSaved?.Invoke();
            CloseRequested?.Invoke(true);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private ProtocolType GetSelectedProtocols()
    {
        var protocols = ProtocolType.None;
        if (SupportsSsh)
        {
            protocols |= ProtocolType.SSH;
        }

        if (SupportsRdp)
        {
            protocols |= ProtocolType.RDP;
        }

        return protocols;
    }

    public async Task InitializeForEditAsync(NexusTerm.Application.DTOs.CredentialSummaryDto credential)
    {
        Id = credential.Id;
        Name = credential.Name;
        Username = credential.Username;
        SelectedIconKey = credential.IconKey;

        // Parse protocols
        SupportsSsh = credential.ProtocolsDisplayText.Contains("SSH");
        SupportsRdp = credential.ProtocolsDisplayText.Contains("RDP");

        PrivateKeyPath = credential.PrivateKeyPath;

        // Fetch and decrypt the existing password
        try
        {
            Password = await _getPasswordUseCase.ExecuteAsync(credential.Id);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to decrypt password: {ex.Message}";
        }
    }

    /// <summary>
    /// Forces WPF to re-read all bindings. Call this after the DataContext has been assigned.
    /// </summary>
    public void ReloadBindings() => OnPropertyChanged(string.Empty);
}
