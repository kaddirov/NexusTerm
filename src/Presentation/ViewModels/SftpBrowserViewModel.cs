using System;
using System.Collections.ObjectModel;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.Core;
using System.IO;
using NexusTerm.Domain.Security;
using System.ComponentModel;
using System.Windows.Data;
using System.Linq;

namespace NexusTerm.Presentation.ViewModels;

public enum SftpSearchScope
{
    CurrentFolder,
    EntireMachine
}

public sealed partial class SftpBrowserViewModel : ViewModelBase, IDisposable
{
    private readonly ISftpService _sftpService;
    private readonly IDialogService _dialogService;
    private readonly IEventAggregator _eventAggregator;
    private string _currentDirectory = "/";
    private bool _isLoading;
    private bool _autoFollowTerminal = true;
    private RemoteFileDto? _selectedFile;
    private string _errorMessage = string.Empty;
    private string _searchText = string.Empty;
    private SftpSearchScope _searchScope = SftpSearchScope.CurrentFolder;
    private readonly ICollectionView _filesView;
    private Views.SftpMultiTabWindow? _editorWindow;
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _loadDirCts;

    public SftpBrowserViewModel(ISftpService sftpService, IDialogService dialogService, IEventAggregator eventAggregator)
    {
        _sftpService = sftpService ?? throw new ArgumentNullException(nameof(sftpService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));
        Files = new ObservableCollection<RemoteFileDto>();

        RefreshCommand = new RelayCommand(async _ => await LoadDirectoryAsync(_currentDirectory));
        ItemDoubleClickedCommand = new RelayCommand(async obj =>
        {
            if (obj is RemoteFileDto file)
                await HandleItemDoubleClicked(file);
        });
        GoUpCommand = new RelayCommand(async _ => await GoUpAsync());
        CreateFileCommand = new RelayCommand(async _ => await CreateNewFileAsync());
        EditFileCommand = new RelayCommand(async obj => 
        {
            var file = obj as RemoteFileDto ?? _selectedFile;
            if (file != null && !file.IsDirectory)
                await EditFileAsync(file);
        });
        DeleteCommand = new RelayCommand(async obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null) await DeleteItemAsync(target);
        });
        CreateDirectoryCommand = new RelayCommand(async _ => await CreateNewDirectoryAsync());
        RenameCommand = new RelayCommand(async obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null) await RenameItemAsync(target);
        });
        DownloadCommand = new RelayCommand(async obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null) await DownloadItemAsync(target);
        });
        UploadCommand = new RelayCommand(async _ => await UploadItemAsync());
        ClearCompletedTransfersCommand = new RelayCommand(_ => ClearCompletedTransfers());
        SearchCommand = new RelayCommand(async _ => await PerformSearchAsync());
        CancelCommand = new RelayCommand(_ => CancelSearch());
        ShowPropertiesCommand = new RelayCommand(async obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null) await ShowPropertiesAsync(target);
        });
        ChangeTerminalDirectoryCommand = new RelayCommand(obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null)
            {
                string targetDir = target.IsDirectory ? target.FullPath : _currentDirectory;
                ChangeTerminalDirectoryRequested?.Invoke(targetDir);
            }
        });

        _filesView = CollectionViewSource.GetDefaultView(Files);
        _filesView.Filter = FilterFiles;
    }

    private void CancelSearch()
    {
        try
        {
            _searchCts?.Cancel();
        }
        catch { }
    }

    private bool FilterFiles(object obj)
    {
        if (_searchScope == SftpSearchScope.EntireMachine) return true;
        if (string.IsNullOrWhiteSpace(_searchText)) return true;
        if (obj is RemoteFileDto file)
        {
            string pattern = _searchText.Trim();
            if (pattern.Contains("*") || pattern.Contains("?"))
            {
                try
                {
                    string regexPattern = "^" + System.Text.RegularExpressions.Regex.Escape(pattern)
                        .Replace("\\*", ".*")
                        .Replace("\\?", ".") + "$";
                    return System.Text.RegularExpressions.Regex.IsMatch(file.Name, regexPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                }
                catch
                {
                    return file.Name.Contains(pattern, StringComparison.OrdinalIgnoreCase);
                }
            }
            return file.Name.Contains(pattern, StringComparison.OrdinalIgnoreCase);
        }
        return true;
    }

    public ObservableCollection<RemoteFileDto> Files { get; }
    public ObservableCollection<SftpTransferItem> ActiveTransfers { get; } = new();

    public ICommand RefreshCommand { get; }
    public ICommand ItemDoubleClickedCommand { get; }
    public ICommand GoUpCommand { get; }
    public ICommand CreateFileCommand { get; }
    public ICommand EditFileCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand CreateDirectoryCommand { get; }
    public ICommand RenameCommand { get; }
    public ICommand DownloadCommand { get; }
    public ICommand UploadCommand { get; }
    public ICommand ClearCompletedTransfersCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ShowPropertiesCommand { get; }
    public ICommand ChangeTerminalDirectoryCommand { get; }

    public event Action<string>? ChangeTerminalDirectoryRequested;

    public string CurrentDirectory
    {
        get => _currentDirectory;
        set => SetProperty(ref _currentDirectory, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    public RemoteFileDto? SelectedFile
    {
        get => _selectedFile;
        set => SetProperty(ref _selectedFile, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    _ = LoadDirectoryAsync(_currentDirectory);
                }
                else if (SearchScope == SftpSearchScope.CurrentFolder)
                {
                    _filesView.Refresh();
                }
            }
        }
    }

    public bool IsEntireMachineSearch
    {
        get => SearchScope == SftpSearchScope.EntireMachine;
        set
        {
            SearchScope = value ? SftpSearchScope.EntireMachine : SftpSearchScope.CurrentFolder;
        }
    }


    public SftpSearchScope SearchScope
    {
        get => _searchScope;
        set
        {
            if (SetProperty(ref _searchScope, value))
            {
                OnPropertyChanged(nameof(IsEntireMachineSearch));
                if (value == SftpSearchScope.CurrentFolder)
                {
                    _ = LoadDirectoryAsync(_currentDirectory);
                }
                else if (!string.IsNullOrWhiteSpace(SearchText))
                {
                    _ = PerformSearchAsync();
                }
            }
        }
    }


    public SftpSearchScope[] SearchScopes => new[] { SftpSearchScope.CurrentFolder, SftpSearchScope.EntireMachine };

    public async Task PerformSearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            await LoadDirectoryAsync(_currentDirectory);
            return;
        }

        if (SearchScope == SftpSearchScope.CurrentFolder)
        {
            _filesView.Refresh();
            await Task.CompletedTask;
        }
        else
        {
            _searchCts?.Cancel();
            _searchCts?.Dispose();
            _searchCts = new CancellationTokenSource();
            var token = _searchCts.Token;

            try
            {
                IsLoading = true;
                ErrorMessage = string.Empty;

                var searchTask = _sftpService.SearchFilesAsync(SearchText, "/");
                var completedTask = await Task.WhenAny(searchTask, Task.Delay(Timeout.Infinite, token));

                if (token.IsCancellationRequested)
                {
                    return;
                }

                var results = await searchTask;
                
                Files.Clear();
                foreach (var result in results)
                {
                    Files.Add(result);
                }
            }
            catch (OperationCanceledException)
            {
                // Operation canceled by user
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                {
                    ErrorMessage = $"Erreur lors de la recherche globale: {ex.Message}";
                }
            }
            finally
            {
                IsLoading = false;
            }
        }
    }



    public bool AutoFollowTerminal
    {
        get => _autoFollowTerminal;
        set => SetProperty(ref _autoFollowTerminal, value);
    }

    public async Task InitializeAsync()
    {
        if (_sftpService.IsConnected)
        {
            CurrentDirectory = _sftpService.CurrentDirectory;
            await LoadDirectoryAsync(CurrentDirectory);
        }
    }

    /// <summary>
    /// Navigates the SFTP browser to the specified directory if auto-follow is enabled.
    /// </summary>
    public async Task NavigateToDirectoryAsync(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath)) return;
        if (!_sftpService.IsConnected) return;
        if (string.Equals(CurrentDirectory.TrimEnd('/'), directoryPath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)) return;

        try
        {
            await _sftpService.ChangeDirectoryAsync(directoryPath);
            await LoadDirectoryAsync(_sftpService.CurrentDirectory);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"NavigateToDirectoryAsync failed: {ex.Message}");
        }
    }

    private async Task LoadDirectoryAsync(string path)
    {
        _loadDirCts?.Cancel();
        _loadDirCts?.Dispose();
        _loadDirCts = new CancellationTokenSource();
        var token = _loadDirCts.Token;

        try
        {
            IsLoading = true;
            ErrorMessage = string.Empty;

            var listTask = _sftpService.ListDirectoryAsync(path);
            var completedTask = await Task.WhenAny(listTask, Task.Delay(Timeout.Infinite, token));

            if (token.IsCancellationRequested)
            {
                return;
            }

            var items = await listTask;
            
            Files.Clear();
            foreach (var item in items)
            {
                Files.Add(item);
            }

            CurrentDirectory = path;
        }
        catch (OperationCanceledException)
        {
            // Operation canceled
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                ErrorMessage = $"Error loading directory: {ex.Message}";
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task GoUpAsync()
    {
        await _sftpService.ChangeDirectoryAsync("..");
        await LoadDirectoryAsync(_sftpService.CurrentDirectory);
    }


    public void Dispose()
    {
        try
        {
            _searchCts?.Cancel();
            _searchCts?.Dispose();
        }
        catch { }

        try
        {
            _loadDirCts?.Cancel();
            _loadDirCts?.Dispose();
        }
        catch { }

        _sftpService?.Dispose();
    }
}
