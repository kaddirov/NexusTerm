using System.Collections.ObjectModel;
using System.IO;
using System.Security;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

public sealed class SidebarViewModel : ViewModelBase
{
    private readonly ISessionRepository _repository;
    private readonly Func<NewSessionViewModel> _newSessionFactory;
    private readonly ILogger<SidebarViewModel> _logger;
    private readonly IEventAggregator _eventAggregator;
    private readonly IDialogService _dialogService;
    private readonly Services.TreePersistenceService _treePersistenceService;
    private readonly Services.TreeOperationsService _treeOperationsService;
    private readonly ILocalizationService _localizationService;

    private readonly ObservableCollection<SessionTreeNodeViewModel> _rootNodes = new();
    private BulkObservableCollection<SessionTreeNodeViewModel> _sessionTree = new();
    private bool _isLoading;
    private string _searchText = string.Empty;
    private bool _isBulkUpdating = false;
    /// <summary>
    /// Persistent in-memory cache of folder icon overrides that survives tree rebuilds.
    /// Maps folder path → icon key. Only stores non-default (custom) icons.
    /// </summary>
    private readonly Dictionary<string, string> _folderMetadataCache = new(StringComparer.OrdinalIgnoreCase);

    public SidebarViewModel(
        ISessionRepository repository,
        Func<NewSessionViewModel> newSessionFactory,
        ILogger<SidebarViewModel> logger,
        IEventAggregator eventAggregator,
        IDialogService dialogService,
        Services.TreePersistenceService treePersistenceService,
        Services.TreeOperationsService treeOperationsService,
        ILocalizationService localizationService)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _newSessionFactory = newSessionFactory;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _treePersistenceService = treePersistenceService ?? throw new ArgumentNullException(nameof(treePersistenceService));
        _treeOperationsService = treeOperationsService ?? throw new ArgumentNullException(nameof(treeOperationsService));
        _localizationService = localizationService ?? throw new ArgumentNullException(nameof(localizationService));

        // Commands will be initialized here as they are migrated
        RenameFolderCommand = new AsyncRelayCommand(RenameFolderAsync);
        DeleteFolderCommand = new AsyncRelayCommand(DeleteFolderAsync);
        NewFolderCommand = new AsyncRelayCommand(CreateNewFolderAsync);
        DeleteSessionCommand = new AsyncRelayCommand(DeleteSessionAsync);
        MoveSessionToFolderCommand = new AsyncRelayCommand<TreeDragDropArgs>(MoveSessionToFolderAsync);
        ExpandAllCommand = new RelayCommand(_ => SetAllExpanded(true));
        CollapseAllCommand = new RelayCommand(_ => SetAllExpanded(false));
        ConnectTreeNodeCommand = new AsyncRelayCommand(async p => await ConnectTreeNodeAsync(p as SessionTreeNodeViewModel));
        ChangeNodeIconCommand = new AsyncRelayCommand(p => ChangeNodeIconAsync(p as SessionTreeNodeViewModel));
        DuplicateSessionCommand = new AsyncRelayCommand(DuplicateSessionAsync);
    }

    private System.Threading.Timer? _searchDebounceTimer;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                // Debounce search to prevent UI stutter during fast typing
                _searchDebounceTimer?.Dispose();
                _searchDebounceTimer = new System.Threading.Timer(_ =>
                {
                    try
                    {
                        System.Windows.Application.Current?.Dispatcher?.Invoke(() => ApplyFilter());
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error in ApplyFilter debounce");
                    }
                }, null, 300, System.Threading.Timeout.Infinite);
            }
        }
    }

    private void ApplyFilter()
    {
        _isBulkUpdating = true;
        try
        {
            if (string.IsNullOrWhiteSpace(SearchText))
            {
                // Reset all to visible
                Services.TreeFilterService.ResetVisibility(_rootNodes);
            }
            else
            {
                // Recursive filter
                foreach (var node in _rootNodes)
                {
                    Services.TreeFilterService.UpdateNodeVisibility(node, SearchText.Trim());
                }
            }
        }
        finally
        {
            _isBulkUpdating = false;
            RefreshFlatTree();
        }
    }

    public BulkObservableCollection<SessionTreeNodeViewModel> SessionTree
    {
        get => _sessionTree;
        set => SetProperty(ref _sessionTree, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    public ICommand RenameFolderCommand { get; }
    public ICommand DeleteFolderCommand { get; }
    public ICommand NewFolderCommand { get; }
    public ICommand DeleteSessionCommand { get; }
    public ICommand MoveSessionToFolderCommand { get; }
    public ICommand ExpandAllCommand { get; }
    public ICommand CollapseAllCommand { get; }
    public ICommand ConnectTreeNodeCommand { get; }
    public ICommand ChangeNodeIconCommand { get; }
    public ICommand DuplicateSessionCommand { get; }

    // --- Logic migrated from MainWindowViewModel ---

    public async Task ChangeNodeIconAsync(SessionTreeNodeViewModel? node)
    {
        if (node == null)
        {
            return;
        }

        _logger.LogInformation("ChangeNodeIcon requested for '{NodeName}' (IsFolder={IsFolder})", node.Name, node.IsFolder);
        try
        {
            var selectedKey = await _dialogService.ShowIconPickerDialogAsync();
            if (string.IsNullOrEmpty(selectedKey))
            {
                _logger.LogInformation("ChangeNodeIcon cancelled for '{NodeName}'", node.Name);
                return;
            }

            // Update the icon immediately (UI thread, fast)
            node.IconKey = selectedKey;

            // Persist
            await PersistIconChangeAsync(node, selectedKey);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to change icon for node '{NodeName}'", node.Name);
        }
    }

    private async Task PersistIconChangeAsync(SessionTreeNodeViewModel node, string iconKey)
    {
        try
        {
            if (node.IsFolder)
            {
                // Update in-memory cache immediately so the icon survives tree rebuilds
                if (!string.IsNullOrEmpty(node.FolderPath))
                {
                    _folderMetadataCache[node.FolderPath] = iconKey;
                }
                await _treePersistenceService.SaveFolderStructureAsync(_rootNodes, "iconChange");
                _logger.LogInformation("Folder icon persisted: '{FolderPath}' -> '{IconKey}'", node.FolderPath, iconKey);
            }
            else
            {
                var session = await _repository.GetByIdAsync(node.SessionId);
                if (session != null)
                {
                    session = session.WithIconKey(iconKey);
                    await _repository.SaveAsync(session);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist icon change for node '{NodeName}'", node.Name);
        }
    }

    public void SelectSession(Guid sessionId)
    {
        DeselectAll(_rootNodes);
        FindAndExpand(_rootNodes, sessionId);
        RefreshFlatTree();
    }

    private void SetAllExpanded(bool expanded)
    {
        _isBulkUpdating = true;
        try
        {
            SetAllExpandedRecursive(_rootNodes, expanded);
        }
        finally
        {
            _isBulkUpdating = false;
            RefreshFlatTree();
        }
    }

    private void SetAllExpandedRecursive(IEnumerable<SessionTreeNodeViewModel> nodes, bool expanded)
    {
        foreach (var node in nodes)
        {
            if (node.IsFolder)
            {
                node.IsExpanded = expanded;
                SetAllExpandedRecursive(node.Children, expanded);
            }
        }
    }

    private void DeselectAll(IEnumerable<SessionTreeNodeViewModel> nodes)
    {
        foreach (var node in nodes)
        {
            node.IsSelected = false;
            if (node.IsFolder)
            {
                DeselectAll(node.Children);
            }
        }
    }

    private SessionTreeNodeViewModel? FindAndExpand(IEnumerable<SessionTreeNodeViewModel> nodes, Guid sessionId)
    {
        foreach (var node in nodes)
        {
            if (!node.IsFolder && node.SessionId == sessionId)
            {
                node.IsSelected = true;
                return node;
            }
            if (node.IsFolder)
            {
                var found = FindAndExpand(node.Children, sessionId);
                if (found != null)
                {
                    node.IsExpanded = true;
                    return found;
                }
            }
        }
        return null;
    }

    public async Task ConnectTreeNodeAsync(SessionTreeNodeViewModel? node)
    {
        var targetNodes = new List<SessionTreeNodeViewModel>();
        if (node != null && !node.IsFolder)
        {
            targetNodes.Add(node);
        }
        else
        {
            targetNodes.AddRange(_sessionTree.Where(n => n.IsSelected && !n.IsFolder));
        }

        foreach (var target in targetNodes)
        {
            _eventAggregator.Publish(new SessionConnectMessage(target.SessionId));
        }
        await Task.CompletedTask;
    }

    private async Task RenameFolderAsync(object? parameter)
    {
        if (parameter is not SessionTreeNodeViewModel folder || !folder.IsFolder)
        {
            return;
        }

        string? newName = await _dialogService.ShowPromptAsync("Renommer le dossier", "Nouveau nom :", folder.Name);
        if (string.IsNullOrWhiteSpace(newName))
        {
            return;
        }

        string oldPath = folder.FolderPath;
        string newPath = oldPath.Substring(0, oldPath.LastIndexOf('/') + 1) + newName;

        folder.Name = newName;
        folder.FolderPath = newPath;

        await _treeOperationsService.UpdateChildFolderPathsAsync(folder);
        await _treeOperationsService.UpdateSessionFolderPathsAsync(oldPath, newPath);
        await _treePersistenceService.SaveFolderStructureAsync(_rootNodes, "renameFolder");
        await LoadSidebarSessionsAsync();
    }

    private async Task DeleteFolderAsync(object? parameter)
    {
        if (parameter is not SessionTreeNodeViewModel folder || !folder.IsFolder)
        {
            return;
        }

        int sessionCount = _treeOperationsService.CountSessions(folder);
        string message = sessionCount > 0
            ? _localizationService.Format("Msg_DeleteFolderAndSessionsConfirm", folder.Name, sessionCount)
            : _localizationService.Format("Msg_DeleteEmptyFolderConfirm", folder.Name);

        var title = _localizationService.GetString("Cred_DeleteConfirmTitle", "Confirmer la suppression");

        bool confirmed = await _dialogService.ShowConfirmationAsync(title, message);
        if (!confirmed)
        {
            return;
        }

        await _treeOperationsService.MoveChildSessionsToRootAsync(folder);
        _treeOperationsService.RemoveNodeFromTree(_rootNodes, folder);
        await _treePersistenceService.SaveFolderStructureAsync(_rootNodes, "deleteFolder");
        await LoadSidebarSessionsAsync();
    }

    private async Task CreateNewFolderAsync(object? parameter)
    {
        var parentFolder = parameter as SessionTreeNodeViewModel;

        var folderInfo = await _dialogService.ShowNewFolderDialogAsync("Nouveau dossier");
        if (folderInfo == null || string.IsNullOrWhiteSpace(folderInfo.Value.Name))
        {
            return;
        }

        string name = folderInfo.Value.Name;
        string iconKey = folderInfo.Value.IconKey;
        string path = parentFolder == null ? name : $"{parentFolder.FolderPath}/{name}";

        var newNode = new SessionTreeNodeViewModel(name, path, iconKey);
        if (parentFolder == null)
        {
            _rootNodes.Add(newNode);
        }
        else
        {
            parentFolder.Children.Add(newNode);
            parentFolder.IsExpanded = true;
        }

        AttachNodeListener(newNode);
        await _treePersistenceService.SaveFolderStructureAsync(_rootNodes, "createFolder");
        RefreshFlatTree();
    }

    private async Task MoveSessionToFolderAsync(TreeDragDropArgs? parameter)
    {
        if (parameter == null)
        {
            return;
        }

        var sourceNode = parameter.SourceNode;
        var targetNode = parameter.TargetNode;
        var position = parameter.Position;

        if (sourceNode == null)
        {
            return;
        }

        if (targetNode != null && _treeOperationsService.IsDescendantOf(targetNode, sourceNode, _rootNodes))
        {
            return;
        }

        ObservableCollection<SessionTreeNodeViewModel>? targetCollection = null;
        SessionTreeNodeViewModel? newParentNode = null;
        int targetIndex = 0;

        if (targetNode == null)
        {
            targetCollection = _rootNodes;
            newParentNode = null;
            targetIndex = _rootNodes.Count;
        }
        else if (position == DragDropPosition.Inside)
        {
            if (!targetNode.IsFolder)
            {
                return;
            }

            targetCollection = targetNode.Children;
            newParentNode = targetNode;
            targetIndex = targetNode.Children.Count;
            targetNode.IsExpanded = true;
        }
        else
        {
            var parentInfo = _treeOperationsService.FindParentCollection(_rootNodes, targetNode);
            targetCollection = parentInfo.Collection;
            newParentNode = parentInfo.ParentNode;
            if (targetCollection == null)
            {
                return;
            }

            int index = targetCollection.IndexOf(targetNode);
            targetIndex = (position == DragDropPosition.Before) ? index : index + 1;
        }

        var (sourceCollection, sourceParentNode) = _treeOperationsService.FindParentCollection(_rootNodes, sourceNode);
        if (sourceCollection == null)
        {
            return;
        }

        _isBulkUpdating = true;
        try
        {
            if (sourceCollection == targetCollection)
            {
                int sourceIndex = sourceCollection.IndexOf(sourceNode);
                sourceCollection.Remove(sourceNode);
                if (sourceIndex < targetIndex)
                {
                    targetIndex--;
                }
            }
            else
            {
                sourceCollection.Remove(sourceNode);
            }

            targetIndex = Math.Max(0, Math.Min(targetIndex, targetCollection.Count));
            targetCollection.Insert(targetIndex, sourceNode);

            string newParentPath = newParentNode?.FolderPath ?? "";
            await _treeOperationsService.UpdateNodePathsAndSaveAsync(sourceNode, newParentPath);

            await _treePersistenceService.SaveFolderStructureAsync(_rootNodes, "dragDrop");
            await _treePersistenceService.SaveTreeOrderAsync(_rootNodes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to move tree node '{SourceNodeName}'", sourceNode.Name);
        }
        finally
        {
            _isBulkUpdating = false;
            RefreshFlatTree();
        }
    }

    private async Task DuplicateSessionAsync(object? parameter)
    {
        if (parameter is not SessionTreeNodeViewModel node || node.IsFolder)
        {
            return;
        }

        try
        {
            var original = await _repository.GetByIdAsync(node.SessionId);
            if (original == null)
            {
                return;
            }

            // Simple "(1)" append as requested
            string newName = $"{original.Name} (1)";

            var duplicate = new Session(
                newName,
                original.Host,
                original.Port,
                original.Protocol,
                Guid.NewGuid(),
                original.CredentialId,
                original.IconKey,
                original.UseLegacyMode,
                original.Options,
                original.FolderPath);

            await _repository.SaveAsync(duplicate);
            await LoadSidebarSessionsAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to duplicate session '{SessionName}'", node.Name);
        }
    }

    private async Task DeleteSessionAsync(object? parameter)
    {
        var selectedNodes = new List<SessionTreeNodeViewModel>();
        if (parameter is SessionTreeNodeViewModel node)
        {
            selectedNodes.Add(node);
        }
        else
        {
            // Fallback to all currently selected nodes in the flat tree
            selectedNodes.AddRange(_sessionTree.Where(n => n.IsSelected));
        }

        if (selectedNodes.Count == 0)
        {
            return;
        }

        string confirmMsg = selectedNodes.Count == 1
            ? _localizationService.Format("Msg_DeleteSingleItemConfirm", selectedNodes[0].Name)
            : _localizationService.Format("Msg_DeleteMultipleItemsConfirm", selectedNodes.Count);

        var confirmTitle = _localizationService.GetString("Cred_DeleteConfirmTitle", "Confirmer la suppression");

        bool confirmed = await _dialogService.ShowConfirmationAsync(confirmTitle, confirmMsg);
        if (!confirmed)
        {
            return;
        }

        try
        {
            foreach (var target in selectedNodes)
            {
                if (target.IsFolder)
                {
                    // Since it's a folder, we delete all sessions inside it recursively
                    await _treeOperationsService.DeleteSessionsInFolderRecursiveAsync(target);
                    _treeOperationsService.RemoveNodeFromTree(_rootNodes, target);
                }
                else
                {
                    await _repository.DeleteAsync(target.SessionId);
                }
            }
            await _treePersistenceService.SaveFolderStructureAsync(_rootNodes, "deleteSessions");
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete selected items");
        }
    }

    public async Task InitializeAsync()
    {
        IsLoading = true;
        try
        {
            await LoadSidebarSessionsAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private int _loadCycleId;

    private async Task LoadSidebarSessionsAsync()
    {
        int cycle = ++_loadCycleId;
        _logger.LogInformation("[Load#{Cycle}] Start", cycle);
        try
        {
            var sessions = await Task.Run(async () => await _repository.GetAllAsync(decryptOptions: false));
            var folders = await _treePersistenceService.LoadFolderStructureMetadataAsync();
            var treeOrder = await _treePersistenceService.LoadTreeOrderAsync();

            _isBulkUpdating = true;
            try
            {
                Services.TreeBuilderService.BuildSessionTree(_rootNodes, sessions, folders, treeOrder, _folderMetadataCache);

                foreach (var node in _rootNodes)
                {
                    AttachNodeListener(node);
                }

                if (string.IsNullOrWhiteSpace(SearchText))
                {
                    Services.TreeFilterService.ResetVisibility(_rootNodes);
                }
                else
                {
                    foreach (var node in _rootNodes)
                    {
                        Services.TreeFilterService.UpdateNodeVisibility(node, SearchText.Trim());
                    }
                }
            }
            finally
            {
                _isBulkUpdating = false;
                RefreshFlatTree();
            }

            await _treePersistenceService.SaveTreeOrderAsync(_rootNodes);
            // Always persist folder metadata after a full rebuild to ensure
            // folders.json is never stale or missing (fixes custom icon loss)
            await _treePersistenceService.SaveFolderStructureAsync(_rootNodes, $"Load#{cycle}");
            _logger.LogInformation("[Load#{Cycle}] Done", cycle);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Load#{Cycle}] Failed to load sidebar sessions", cycle);
        }
    }

    private bool _isRefreshingFlatTree = false;

    public void RefreshFlatTree()
    {
        if (_isRefreshingFlatTree)
        {
            return;
        }

        _isRefreshingFlatTree = true;
        try
        {
            var flatList = Services.TreeBuilderService.BuildFlatList(_rootNodes);
            SessionTree.ReplaceRange(flatList);
        }
        finally
        {
            _isRefreshingFlatTree = false;
        }
    }

    private void AttachNodeListener(SessionTreeNodeViewModel node)
    {
        node.PropertyChanged -= OnNodePropertyChanged;
        node.PropertyChanged += OnNodePropertyChanged;
        node.Children.CollectionChanged -= OnChildrenCollectionChanged;
        node.Children.CollectionChanged += OnChildrenCollectionChanged;
        foreach (var child in node.Children)
        {
            AttachNodeListener(child);
        }
    }

    private void OnNodePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_isBulkUpdating)
        {
            return;
        }

        if (e.PropertyName == nameof(SessionTreeNodeViewModel.IsExpanded))
        {
            if (sender is SessionTreeNodeViewModel node)
            {
                if (node.IsExpanded)
                {
                    int index = SessionTree.IndexOf(node);
                    if (index >= 0)
                    {
                        var descendants = new List<SessionTreeNodeViewModel>();
                        var ancestorHasNext = new List<bool>(node.AncestorHasNext ?? Array.Empty<bool>());
                        Services.TreeBuilderService.GetVisibleDescendantsFlat(node, descendants, ancestorHasNext, node.HasNext);
                        if (descendants.Count > 0)
                        {
                            SessionTree.InsertRange(index + 1, descendants);
                            return;
                        }
                    }
                }
                else
                {
                    int index = SessionTree.IndexOf(node);
                    if (index >= 0)
                    {
                        int countToRemove = 0;
                        for (int i = index + 1; i < SessionTree.Count; i++)
                        {
                            if (SessionTree[i].Depth > node.Depth)
                            {
                                countToRemove++;
                            }
                            else
                            {
                                break;
                            }
                        }
                        if (countToRemove > 0)
                        {
                            SessionTree.RemoveRange(index + 1, countToRemove);
                            return;
                        }
                    }
                }
            }
        }

        if (e.PropertyName == nameof(SessionTreeNodeViewModel.IsExpanded) ||
            e.PropertyName == nameof(SessionTreeNodeViewModel.IsVisible))
        {
            RefreshFlatTree();
        }
    }

    private void OnChildrenCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
        {
            foreach (SessionTreeNodeViewModel item in e.NewItems)
            {
                AttachNodeListener(item);
            }
        }

        if (!_isBulkUpdating)
        {
            RefreshFlatTree();
        }
    }

    public void RequestNewSession(SessionTreeNodeViewModel? folderNode = null)
    {
        var vm = _newSessionFactory();
        if (folderNode != null && folderNode.IsFolder)
        {
            vm.FolderPath = folderNode.FolderPath;
        }
        _eventAggregator.Publish(new ShowNewSessionMessage(vm));
    }

    /// <summary>
    /// Updates the active/connected state of all sessions displayed in the sidebar.
    /// </summary>
    public void UpdateActiveSessions(System.Collections.Generic.HashSet<Guid> activeSessionIds)
    {
        UpdateActiveSessionsRecursive(_rootNodes, activeSessionIds);
    }

    private void UpdateActiveSessionsRecursive(System.Collections.Generic.IEnumerable<SessionTreeNodeViewModel> nodes, System.Collections.Generic.HashSet<Guid> activeSessionIds)
    {
        foreach (var node in nodes)
        {
            if (node.IsSession)
            {
                node.IsConnected = activeSessionIds.Contains(node.SessionId);
            }
            else if (node.IsFolder)
            {
                UpdateActiveSessionsRecursive(node.Children, activeSessionIds);
            }
        }
    }
}

