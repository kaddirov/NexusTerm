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
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadDirCts;
    private readonly SemaphoreSlim _transferSemaphore = new(3, 3);
    private string? _homeDirectory;
    private int _isNavigating;

    public SftpBrowserViewModel(ISftpService sftpService, IDialogService dialogService, IEventAggregator eventAggregator)
    {
        _sftpService = sftpService ?? throw new ArgumentNullException(nameof(sftpService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));
        Files = new ObservableCollection<RemoteFileDto>();

        RefreshCommand = new AsyncRelayCommand(() => LoadDirectoryAsync(_currentDirectory));
        InitializeSyncCommand();
        ToggleBookmarkCommand = new RelayCommand(_ => ToggleBookmark());
        NavigateToBookmarkCommand = new AsyncRelayCommand(async obj =>
        {
            if (obj is string path && !string.IsNullOrWhiteSpace(path))
            {
                await LoadDirectoryAsync(path);
            }
        });
        RemoveBookmarkCommand = new RelayCommand(obj =>
        {
            if (obj is string path && Bookmarks.Remove(path))
            {
                SaveBookmarks();
                OnPropertyChanged(nameof(IsCurrentPathBookmarked));
            }
        });
        LoadBookmarks();
        ItemDoubleClickedCommand = new AsyncRelayCommand(async obj =>
        {
            if (obj is RemoteFileDto file)
            {
                await HandleItemDoubleClicked(file);
            }
        });
        GoUpCommand = new AsyncRelayCommand(GoUpAsync);
        CreateFileCommand = new AsyncRelayCommand(CreateNewFileAsync);
        EditFileCommand = new AsyncRelayCommand(async obj =>
        {
            var file = obj as RemoteFileDto ?? _selectedFile;
            if (file != null && !file.IsDirectory)
            {
                await EditFileAsync(file);
            }
        });
        DeleteCommand = new AsyncRelayCommand(async obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null)
            {
                await DeleteItemAsync(target);
            }
        });
        CreateDirectoryCommand = new AsyncRelayCommand(CreateNewDirectoryAsync);
        RenameCommand = new AsyncRelayCommand(async obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null)
            {
                await RenameItemAsync(target);
            }
        });
        DownloadCommand = new AsyncRelayCommand(async obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null)
            {
                await DownloadItemAsync(target);
            }
        });
        UploadCommand = new AsyncRelayCommand(UploadItemAsync);
        ClearCompletedTransfersCommand = new RelayCommand(_ => ClearCompletedTransfers());
        SearchCommand = new AsyncRelayCommand(PerformSearchAsync);
        CancelCommand = new RelayCommand(_ => CancelSearch());
        ShowPropertiesCommand = new AsyncRelayCommand(async obj =>
        {
            var target = obj as RemoteFileDto ?? _selectedFile;
            if (target != null)
            {
                await ShowPropertiesAsync(target);
            }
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
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SFTP cancel search failed: {ex.Message}");
        }
    }

    private bool FilterFiles(object obj)
    {
        if (_searchScope == SftpSearchScope.EntireMachine)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
        {
            return true;
        }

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
                    return System.Text.RegularExpressions.Regex.IsMatch(
                        file.Name,
                        regexPattern,
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase,
                        TimeSpan.FromMilliseconds(200));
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
    public ObservableCollection<string> Bookmarks { get; } = new();

    public ICommand ToggleBookmarkCommand { get; }
    public ICommand NavigateToBookmarkCommand { get; }
    public ICommand RemoveBookmarkCommand { get; }

    public bool IsCurrentPathBookmarked => Bookmarks.Contains(_currentDirectory, StringComparer.Ordinal);

    private static string BookmarksFilePath =>
        Path.Combine(NexusTerm.Domain.Common.AppDataPaths.BaseDataDirectory, "sftp_bookmarks.json");

    private void ToggleBookmark()
    {
        if (string.IsNullOrWhiteSpace(_currentDirectory))
        {
            return;
        }

        if (Bookmarks.Contains(_currentDirectory, StringComparer.Ordinal))
        {
            Bookmarks.Remove(_currentDirectory);
        }
        else
        {
            Bookmarks.Add(_currentDirectory);
        }
        SaveBookmarks();
        OnPropertyChanged(nameof(IsCurrentPathBookmarked));
    }

    private void LoadBookmarks()
    {
        try
        {
            if (!File.Exists(BookmarksFilePath))
            {
                return;
            }

            var json = File.ReadAllText(BookmarksFilePath);
            var list = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.List<string>>(json);
            if (list == null)
            {
                return;
            }

            Bookmarks.Clear();
            foreach (var p in list.Distinct(StringComparer.Ordinal))
            {
                if (!string.IsNullOrWhiteSpace(p))
                {
                    Bookmarks.Add(p);
                }
            }
            OnPropertyChanged(nameof(IsCurrentPathBookmarked));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load SFTP bookmarks: {ex.Message}");
        }
    }

    private void SaveBookmarks()
    {
        try
        {
            var dir = Path.GetDirectoryName(BookmarksFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = System.Text.Json.JsonSerializer.Serialize(Bookmarks.ToList(), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(BookmarksFilePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save SFTP bookmarks: {ex.Message}");
        }
    }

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
        set
        {
            if (SetProperty(ref _currentDirectory, value))
            {
                OnPropertyChanged(nameof(IsCurrentPathBookmarked));
            }
        }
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
                CancelAndDisposeCts(ref _searchDebounceCts);
                if (SearchScope == SftpSearchScope.CurrentFolder)
                {
                    _filesView.Refresh();
                }
                else if (string.IsNullOrWhiteSpace(value))
                {
                    _ = LoadDirectoryAsync(_currentDirectory);
                }
                else
                {
                    var cts = new CancellationTokenSource();
                    _searchDebounceCts = cts;
                    var token = cts.Token;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(250, token);
                            if (token.IsCancellationRequested)
                            {
                                return;
                            }

                            var dispatcher = System.Windows.Application.Current?.Dispatcher;
                            if (dispatcher != null)
                            {
                                await dispatcher.InvokeAsync(() => PerformSearchAsync()).Task.Unwrap();
                            }
                        }
                        catch (OperationCanceledException) { }
                    });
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
            CancelAndDisposeCts(ref _loadDirCts);
            CancelAndDisposeCts(ref _searchCts);
            var cts = new CancellationTokenSource();
            _searchCts = cts;
            var token = cts.Token;

            try
            {
                IsLoading = true;
                ErrorMessage = string.Empty;

                var searchTask = _sftpService.SearchFilesAsync(SearchText, "/");
                var completedTask = await Task.WhenAny(searchTask, Task.Delay(Timeout.Infinite, token));

                if (token.IsCancellationRequested)
                {
                    _ = searchTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    return;
                }

                var results = await searchTask;
                if (token.IsCancellationRequested)
                {
                    return;
                }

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
                if (!token.IsCancellationRequested)
                {
                    IsLoading = false;
                }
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
            _homeDirectory = _sftpService.CurrentDirectory;
            CurrentDirectory = _sftpService.CurrentDirectory;
            await LoadDirectoryAsync(CurrentDirectory);
        }
    }

    /// <summary>
    /// Navigates the SFTP browser to the specified directory if auto-follow is enabled.
    /// </summary>
    public async Task NavigateToDirectoryAsync(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            return;
        }

        if (!_sftpService.IsConnected)
        {
            return;
        }

        string targetPath = directoryPath.Trim();
        if (targetPath == "~" || targetPath.StartsWith("~/", StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(_homeDirectory))
            {
                return;
            }

            string home = _homeDirectory.TrimEnd('/');
            targetPath = targetPath == "~"
                ? (string.IsNullOrEmpty(home) ? "/" : home)
                : $"{home}{targetPath.Substring(1)}";
        }

        if (string.Equals(CurrentDirectory.TrimEnd('/'), targetPath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _isNavigating, 1, 0) != 0)
        {
            return;
        }

        try
        {
            await _sftpService.ChangeDirectoryAsync(targetPath);
            await LoadDirectoryAsync(_sftpService.CurrentDirectory);
        }
        catch (OperationCanceledException)
        {
            // Ignore cancelled or stale navigation updates
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"NavigateToDirectoryAsync failed: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _isNavigating, 0);
        }
    }

    private static void CancelAndDisposeCts(ref CancellationTokenSource? ctsField)
    {
        var old = Interlocked.Exchange(ref ctsField, null);
        if (old == null)
        {
            return;
        }

        try
        {
            old.Cancel();
            old.Dispose();
        }
        catch { }
    }

    private async Task LoadDirectoryAsync(string path)
    {
        CancelAndDisposeCts(ref _searchCts);
        CancelAndDisposeCts(ref _loadDirCts);
        var cts = new CancellationTokenSource();
        _loadDirCts = cts;
        var token = cts.Token;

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
            if (token.IsCancellationRequested)
            {
                return;
            }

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
            if (!token.IsCancellationRequested)
            {
                IsLoading = false;
            }
        }
    }

    private async Task GoUpAsync()
    {
        await _sftpService.ChangeDirectoryAsync("..");
        await LoadDirectoryAsync(_sftpService.CurrentDirectory);
    }


    public void Dispose()
    {
        CancelAndDisposeCts(ref _searchDebounceCts);
        CancelAndDisposeCts(ref _searchCts);
        CancelAndDisposeCts(ref _loadDirCts);

        foreach (var transfer in ActiveTransfers)
        {
            try
            {
                transfer.CancelCommand.Execute(null);
            }
            catch { }
        }

        try
        {
            _transferSemaphore.Dispose();
        }
        catch { }

        _sftpService?.Dispose();
    }
}
