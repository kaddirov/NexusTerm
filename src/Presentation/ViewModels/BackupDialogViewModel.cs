using System.Collections.ObjectModel;
using System.Linq;
using System.Security;
using System.Windows.Input;
using NexusTerm.Presentation.Core;
using Microsoft.Win32;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>Represents a selectable credential row during selective backup export.</summary>
public sealed class SelectableCredentialItem : ViewModelBase
{
    private bool _isSelected = true;

    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class BackupDialogViewModel : ViewModelBase
{
    private string _filePath = string.Empty;
    private string _password = string.Empty;
    private string _title = "Sauvegarde de la configuration";
    private string _actionLabel = "Exporter";
    private readonly bool _isExport;
    private readonly string _fileFilter = "NexusTerm Backup (*.ntbx)|*.ntbx";

    private readonly NexusTerm.Application.Interfaces.IDialogService? _dialogService;

    public BackupDialogViewModel(bool isExport, string? fileFilter = null, NexusTerm.Application.Interfaces.IDialogService? dialogService = null)
    {
        _isExport = isExport;
        _dialogService = dialogService;
        if (!string.IsNullOrEmpty(fileFilter))
        {
            _fileFilter = fileFilter;
        }

        Title = isExport
            ? Services.LocalizationManager.GetString("Backup_TitleExport", "Exporter la configuration")
            : Services.LocalizationManager.GetString("Backup_TitleImport", "Importer la configuration");
        ActionLabel = isExport
            ? Services.LocalizationManager.GetString("Settings_ExportBtn", "Exporter")
            : Services.LocalizationManager.GetString("Settings_ImportBtn", "Importer");

        BrowseCommand = new AsyncRelayCommand(BrowseAsync);
        ConfirmCommand = new RelayCommand(Confirm, CanConfirm);
        SelectAllCommand = new RelayCommand(() => SetAllCredentialsSelected(true));
        SelectNoneCommand = new RelayCommand(() => SetAllCredentialsSelected(false));
    }

    private bool _exportAllCredentials = true;

    public bool IsExport => _isExport;

    public bool ExportAllCredentials
    {
        get => _exportAllCredentials;
        set
        {
            if (SetProperty(ref _exportAllCredentials, value))
            {
                OnPropertyChanged(nameof(ExportSelectedCredentials));
            }
        }
    }

    public bool ExportSelectedCredentials
    {
        get => !_exportAllCredentials;
        set => ExportAllCredentials = !value;
    }

    public ObservableCollection<SelectableCredentialItem> Credentials { get; } = new();

    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }

    /// <summary>Returns null to export all credentials, or the checked credential IDs when selective mode is active.</summary>
    public IReadOnlyCollection<Guid>? GetSelectedCredentialIds() =>
        ExportAllCredentials
            ? null
            : Credentials.Where(c => c.IsSelected).Select(c => c.Id).ToList();

    private void SetAllCredentialsSelected(bool selected)
    {
        foreach (var item in Credentials)
        {
            item.IsSelected = selected;
        }
    }

    public string Title { get => _title; set => SetProperty(ref _title, value); }
    public string ActionLabel { get => _actionLabel; set => SetProperty(ref _actionLabel, value); }

    public string FilePath
    {
        get => _filePath;
        set => SetProperty(ref _filePath, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public ICommand BrowseCommand { get; }
    public ICommand ConfirmCommand { get; }

    public event Action? CloseRequested;
    public bool DialogResult { get; private set; }

    private async Task BrowseAsync()
    {
        if (_dialogService != null)
        {
            if (_isExport)
            {
                var selected = await _dialogService.ShowSaveFileDialogAsync(
                    defaultFileName: $"NexusTerm_Backup_{DateTime.Now:yyyyMMdd}",
                    filter: _fileFilter);
                if (!string.IsNullOrEmpty(selected))
                {
                    FilePath = selected;
                }
            }
            else
            {
                var selected = await _dialogService.ShowOpenFileDialogAsync(filter: _fileFilter);
                if (!string.IsNullOrEmpty(selected))
                {
                    FilePath = selected;
                }
            }
            return;
        }

        if (_isExport)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = _fileFilter,
                FileName = $"NexusTerm_Backup_{DateTime.Now:yyyyMMdd}"
            };
            if (dialog.ShowDialog() == true)
            {
                FilePath = dialog.FileName;
            }
        }
        else
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = _fileFilter
            };
            if (dialog.ShowDialog() == true)
            {
                FilePath = dialog.FileName;
            }
        }
    }

    private bool CanConfirm()
    {
        return !string.IsNullOrWhiteSpace(FilePath) && !string.IsNullOrWhiteSpace(Password) && Password.Length >= 4;
    }

    private void Confirm()
    {
        DialogResult = true;
        CloseRequested?.Invoke();
    }
}
