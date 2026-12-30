using System.Collections.ObjectModel;
using System.Windows.Input;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;
using NexusTerm.Presentation.Core;
using NexusTerm.Presentation.Services;

namespace NexusTerm.Presentation.ViewModels;

public class CommandSnippetItemViewModel : ViewModelBase
{
    private readonly CommandSnippet _model;

    public CommandSnippetItemViewModel(CommandSnippet model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
    }

    public CommandSnippet Model => _model;

    public string Id => _model.Id;

    public string Title
    {
        get => _model.Title;
        set
        {
            if (_model.Title != value)
            {
                _model.Title = value;
                OnPropertyChanged();
            }
        }
    }

    public string CommandText
    {
        get => _model.CommandText;
        set
        {
            if (_model.CommandText != value)
            {
                _model.CommandText = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasParameters));
            }
        }
    }

    public string Category
    {
        get => _model.Category;
        set
        {
            if (_model.Category != value)
            {
                _model.Category = value;
                OnPropertyChanged();
            }
        }
    }

    public string Description
    {
        get => _model.Description;
        set
        {
            if (_model.Description != value)
            {
                _model.Description = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsSystem => _model.IsSystem;
    public bool IsUserEditable => !_model.IsSystem;
    public bool HasParameters => _model.ExtractParameters().Count > 0;
    public string TypeBadgeText => _model.IsSystem ? "Système (Lecture seule)" : "Personnalisée";
    public string TypeBadgeColor => _model.IsSystem ? "#3B82F6" : "#10B981";
}

public class CommandLibraryViewModel : ViewModelBase
{
    private readonly ICommandLibraryService _commandService;
    private readonly IToastService _toastService;

    private string _searchText = string.Empty;
    private string _selectedCategory = "Toutes";
    private CommandSnippetItemViewModel? _selectedCommand;
    private bool _isEditing;
    private bool _isNewCommand;

    // Form inputs for add/edit
    private string _editTitle = string.Empty;
    private string _editCommandText = string.Empty;
    private string _editCategory = "Général";
    private string _editDescription = string.Empty;

    public ObservableCollection<CommandSnippetItemViewModel> Commands { get; } = new();
    public ObservableCollection<string> Categories { get; } = new();
    public ObservableCollection<string> AvailableCategories { get; } = new();

    public ICommand AddCommandCommand { get; }
    public ICommand EditCommandCommand { get; }
    public ICommand DuplicateCommandCommand { get; }
    public ICommand DeleteCommandCommand { get; }
    public ICommand CopyCommandCommand { get; }
    public ICommand SaveCommandCommand { get; }
    public ICommand CancelEditCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }

    public CommandLibraryViewModel(ICommandLibraryService commandService, IToastService toastService)
    {
        _commandService = commandService ?? throw new ArgumentNullException(nameof(commandService));
        _toastService = toastService ?? throw new ArgumentNullException(nameof(toastService));

        AddCommandCommand = new RelayCommand(StartNewCommand);
        EditCommandCommand = new RelayCommand(StartEditCommand, () => SelectedCommand != null && SelectedCommand.IsUserEditable);
        DuplicateCommandCommand = new RelayCommand(DuplicateCommand, () => SelectedCommand != null);
        DeleteCommandCommand = new RelayCommand(DeleteCommand, () => SelectedCommand != null && SelectedCommand.IsUserEditable);
        CopyCommandCommand = new RelayCommand(CopyCommand, () => SelectedCommand != null && !string.IsNullOrWhiteSpace(SelectedCommand.CommandText));
        SaveCommandCommand = new RelayCommand(SaveCommand);
        CancelEditCommand = new RelayCommand(CancelEdit);
        RefreshCommand = new RelayCommand(LoadCommands);
        MoveUpCommand = new RelayCommand(MoveUp, CanMoveUp);
        MoveDownCommand = new RelayCommand(MoveDown, CanMoveDown);

        LoadCommands();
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

    public string SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (SetProperty(ref _selectedCategory, value))
            {
                ApplyFilter();
            }
        }
    }

    public CommandSnippetItemViewModel? SelectedCommand
    {
        get => _selectedCommand;
        set
        {
            if (SetProperty(ref _selectedCommand, value))
            {
                if (!_isEditing && value != null)
                {
                    EditTitle = value.Title;
                    EditCommandText = value.CommandText;
                    EditCategory = value.Category;
                    EditDescription = value.Description;
                }
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsEditing
    {
        get => _isEditing;
        set => SetProperty(ref _isEditing, value);
    }

    public bool IsNewCommand
    {
        get => _isNewCommand;
        set => SetProperty(ref _isNewCommand, value);
    }

    public string EditTitle
    {
        get => _editTitle;
        set => SetProperty(ref _editTitle, value);
    }

    public string EditCommandText
    {
        get => _editCommandText;
        set => SetProperty(ref _editCommandText, value);
    }

    public string EditCategory
    {
        get => _editCategory;
        set => SetProperty(ref _editCategory, value);
    }

    public string EditDescription
    {
        get => _editDescription;
        set => SetProperty(ref _editDescription, value);
    }

    public void LoadCommands()
    {
        var all = _commandService.GetAllCommands();

        // Update categories
        var catSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Toutes" };
        var rawCats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var cmd in all)
        {
            if (!string.IsNullOrWhiteSpace(cmd.Category))
            {
                catSet.Add(cmd.Category);
                rawCats.Add(cmd.Category);
            }
        }

        Categories.Clear();
        foreach (var cat in catSet)
        {
            Categories.Add(cat);
        }

        AvailableCategories.Clear();
        foreach (var cat in rawCats.OrderBy(c => c))
        {
            AvailableCategories.Add(cat);
        }

        ApplyFilter();
    }

    private void ApplyFilter(string? targetSelectedId = null)
    {
        var all = _commandService.GetAllCommands();
        var filtered = all.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SelectedCategory) && SelectedCategory != "Toutes")
        {
            filtered = filtered.Where(c => string.Equals(c.Category, SelectedCategory, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            string q = SearchText.Trim();
            filtered = filtered.Where(c =>
                c.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.CommandText.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.Description.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        Commands.Clear();
        foreach (var item in filtered)
        {
            Commands.Add(new CommandSnippetItemViewModel(item));
        }

        string? preferredId = targetSelectedId ?? SelectedCommand?.Id;
        if (!string.IsNullOrEmpty(preferredId))
        {
            SelectedCommand = Commands.FirstOrDefault(c => c.Id == preferredId) ?? Commands.FirstOrDefault();
        }
        else
        {
            SelectedCommand = Commands.FirstOrDefault();
        }

        RelayCommand.RaiseCanExecuteChanged();
    }

    private void StartNewCommand()
    {
        IsEditing = true;
        IsNewCommand = true;
        EditTitle = "Nouvelle commande";
        EditCommandText = "";
        EditCategory = SelectedCategory != "Toutes" ? SelectedCategory : "Personnalisé";
        EditDescription = "";
    }

    private void StartEditCommand()
    {
        if (SelectedCommand == null || !SelectedCommand.IsUserEditable)
        {
            return;
        }

        IsEditing = true;
        IsNewCommand = false;
        EditTitle = SelectedCommand.Title;
        EditCommandText = SelectedCommand.CommandText;
        EditCategory = SelectedCommand.Category;
        EditDescription = SelectedCommand.Description;
    }

    private void DuplicateCommand()
    {
        if (SelectedCommand == null)
        {
            return;
        }

        IsEditing = true;
        IsNewCommand = true;
        EditTitle = SelectedCommand.Title + " (Copie)";
        EditCommandText = SelectedCommand.CommandText;
        EditCategory = SelectedCommand.Category;
        EditDescription = SelectedCommand.Description;
    }

    private void CancelEdit()
    {
        IsEditing = false;
        IsNewCommand = false;
        if (SelectedCommand != null)
        {
            EditTitle = SelectedCommand.Title;
            EditCommandText = SelectedCommand.CommandText;
            EditCategory = SelectedCommand.Category;
            EditDescription = SelectedCommand.Description;
        }
    }

    private void SaveCommand()
    {
        if (string.IsNullOrWhiteSpace(EditTitle))
        {
            _toastService.Warning(LocalizationManager.GetString("Msg_CmdTitleRequired", "Le titre de la commande est requis."));
            return;
        }

        if (string.IsNullOrWhiteSpace(EditCommandText))
        {
            _toastService.Warning(LocalizationManager.GetString("Msg_CmdTextRequired", "Le texte de la commande est requis."));
            return;
        }

        string category = string.IsNullOrWhiteSpace(EditCategory) ? "Personnalisé" : EditCategory.Trim();

        if (IsNewCommand)
        {
            var snippet = new CommandSnippet
            {
                Id = Guid.NewGuid().ToString(),
                Title = EditTitle.Trim(),
                CommandText = EditCommandText.Trim(),
                Category = category,
                Description = EditDescription.Trim(),
                IsSystem = false,
                CreatedAt = DateTime.UtcNow
            };
            _commandService.AddUserCommand(snippet);
            _toastService.Success(LocalizationManager.GetString("Msg_CmdAdded", "Commande personnalisée ajoutée avec succès."));
        }
        else if (SelectedCommand != null && SelectedCommand.IsUserEditable)
        {
            var snippet = new CommandSnippet
            {
                Id = SelectedCommand.Id,
                Title = EditTitle.Trim(),
                CommandText = EditCommandText.Trim(),
                Category = category,
                Description = EditDescription.Trim(),
                IsSystem = false
            };
            _commandService.UpdateUserCommand(snippet);
            _toastService.Success(LocalizationManager.GetString("Msg_CmdUpdated", "Commande mise à jour."));
        }

        IsEditing = false;
        IsNewCommand = false;
        LoadCommands();
    }

    private void CopyCommand()
    {
        if (SelectedCommand == null || string.IsNullOrWhiteSpace(SelectedCommand.CommandText))
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(SelectedCommand.CommandText);
            _toastService.Success(LocalizationManager.GetString("Msg_CmdCopied", "Commande copiée dans le presse-papiers."));
        }
        catch (Exception ex)
        {
            _toastService.Warning($"Échec de la copie : {ex.Message}");
        }
    }

    private void DeleteCommand()
    {
        if (SelectedCommand == null || !SelectedCommand.IsUserEditable)
        {
            return;
        }

        _commandService.DeleteUserCommand(SelectedCommand.Id);
        _toastService.Information(LocalizationManager.GetString("Msg_CmdDeleted", "Commande supprimée."));
        LoadCommands();
    }

    private bool CanMoveUp()
    {
        if (SelectedCommand == null)
        {
            return false;
        }

        var list = SelectedCommand.IsUserEditable
            ? _commandService.GetUserCommands()
            : _commandService.GetSystemCommands();
        if (list.Count <= 1)
        {
            return false;
        }

        int index = list.ToList().FindIndex(c => c.Id == SelectedCommand.Id);
        return index > 0;
    }

    private bool CanMoveDown()
    {
        if (SelectedCommand == null)
        {
            return false;
        }

        var list = SelectedCommand.IsUserEditable
            ? _commandService.GetUserCommands()
            : _commandService.GetSystemCommands();
        if (list.Count <= 1)
        {
            return false;
        }

        int index = list.ToList().FindIndex(c => c.Id == SelectedCommand.Id);
        return index >= 0 && index < list.Count - 1;
    }

    private void MoveUp()
    {
        if (SelectedCommand == null)
        {
            return;
        }

        string currentId = SelectedCommand.Id;
        bool moved = SelectedCommand.IsUserEditable
            ? _commandService.MoveUpUserCommand(currentId)
            : _commandService.MoveUpSystemCommand(currentId);
        if (moved)
        {
            ApplyFilter(currentId);
        }
    }

    private void MoveDown()
    {
        if (SelectedCommand == null)
        {
            return;
        }

        string currentId = SelectedCommand.Id;
        bool moved = SelectedCommand.IsUserEditable
            ? _commandService.MoveDownUserCommand(currentId)
            : _commandService.MoveDownSystemCommand(currentId);
        if (moved)
        {
            ApplyFilter(currentId);
        }
    }
}
