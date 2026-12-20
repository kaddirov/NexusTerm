using System;
using System.Security;
using System.Threading.Tasks;
using System.Windows.Input;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.UseCases;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// Wrapper ViewModel for CredentialSummaryDto in the view list.
/// Manages the state and on-demand decryption of the password.
/// </summary>
public sealed class CredentialItemViewModel : ViewModelBase
{
    private readonly GetCredentialPlaintextPasswordUseCase _getPasswordUseCase;
    private bool _isPasswordVisible;
    private string _plaintextPassword = string.Empty;
    private bool _hasDecrypted;

    public CredentialSummaryDto Model { get; }

    public Guid Id => Model.Id;
    public string Name => Model.Name;
    public string Username => Model.Username;
    public string ProtocolsDisplayText => Model.ProtocolsDisplayText;
    public DateTime CreatedAt => Model.CreatedAt;
    public string IconKey => Model.IconKey;
    public string? PrivateKeyPath => Model.PrivateKeyPath;

    public bool IsPasswordVisible
    {
        get => _isPasswordVisible;
        set
        {
            if (SetProperty(ref _isPasswordVisible, value))
            {
                OnPropertyChanged(nameof(DisplayPassword));
            }
        }
    }

    public string DisplayPassword
    {
        get
        {
            if (!IsPasswordVisible)
            {
                return "••••••••";
            }

            if (!_hasDecrypted)
            {
                return "Chargement...";
            }

            return _plaintextPassword;
        }
    }

    public ICommand TogglePasswordVisibilityCommand { get; }

    public CredentialItemViewModel(CredentialSummaryDto model, GetCredentialPlaintextPasswordUseCase getPasswordUseCase)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _getPasswordUseCase = getPasswordUseCase ?? throw new ArgumentNullException(nameof(getPasswordUseCase));
        
        TogglePasswordVisibilityCommand = new AsyncRelayCommand(TogglePasswordVisibilityAsync);
    }

    private async Task TogglePasswordVisibilityAsync()
    {
        IsPasswordVisible = !IsPasswordVisible;
        if (IsPasswordVisible && !_hasDecrypted)
        {
            await DecryptPasswordAsync();
        }
    }

    public async Task<string> GetPlaintextPasswordAsync()
    {
        if (!_hasDecrypted)
        {
            await DecryptPasswordAsync();
        }
        return _plaintextPassword;
    }

    private async Task DecryptPasswordAsync()
    {
        try
        {
            using SecureString securePassword = await _getPasswordUseCase.ExecuteAsync(Model.Id);
            if (securePassword != null)
            {
                IntPtr ptr = System.Runtime.InteropServices.Marshal.SecureStringToBSTR(securePassword);
                try
                {
                    _plaintextPassword = System.Runtime.InteropServices.Marshal.PtrToStringBSTR(ptr);
                }
                finally
                {
                    System.Runtime.InteropServices.Marshal.ZeroFreeBSTR(ptr);
                }
            }
            _hasDecrypted = true;
            OnPropertyChanged(nameof(DisplayPassword));
        }
        catch (Exception ex)
        {
            _plaintextPassword = $"[Erreur: {ex.Message}]";
            _hasDecrypted = true;
            OnPropertyChanged(nameof(DisplayPassword));
        }
    }
}
