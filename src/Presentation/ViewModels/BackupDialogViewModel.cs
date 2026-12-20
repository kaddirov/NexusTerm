using System.Security;
using System.Windows.Input;
using NexusTerm.Presentation.Core;
using Microsoft.Win32;

namespace NexusTerm.Presentation.ViewModels;

public sealed class BackupDialogViewModel : ViewModelBase
{
    private string _filePath = string.Empty;
    private string _password = string.Empty;
    private string _title = "Sauvegarde de la configuration";
    private string _actionLabel = "Exporter";
    private bool _isExport;
    private string _fileFilter = "NexusTerm Backup (*.ntbx)|*.ntbx";

    private readonly NexusTerm.Application.Interfaces.IDialogService? _dialogService;

    public BackupDialogViewModel(bool isExport, string? fileFilter = null, NexusTerm.Application.Interfaces.IDialogService? dialogService = null)
    {
        _isExport = isExport;
        _dialogService = dialogService;
        if (!string.IsNullOrEmpty(fileFilter)) _fileFilter = fileFilter;
        
        Title = isExport 
            ? Services.LocalizationManager.GetString("Backup_TitleExport", "Exporter la configuration") 
            : Services.LocalizationManager.GetString("Backup_TitleImport", "Importer la configuration");
        ActionLabel = isExport 
            ? Services.LocalizationManager.GetString("Settings_ExportBtn", "Exporter") 
            : Services.LocalizationManager.GetString("Settings_ImportBtn", "Importer");

        BrowseCommand = new AsyncRelayCommand(BrowseAsync);
        ConfirmCommand = new RelayCommand(Confirm, CanConfirm);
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
                if (!string.IsNullOrEmpty(selected)) FilePath = selected;
            }
            else
            {
                var selected = await _dialogService.ShowOpenFileDialogAsync(filter: _fileFilter);
                if (!string.IsNullOrEmpty(selected)) FilePath = selected;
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
            if (dialog.ShowDialog() == true) FilePath = dialog.FileName;
        }
        else
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = _fileFilter
            };
            if (dialog.ShowDialog() == true) FilePath = dialog.FileName;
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
