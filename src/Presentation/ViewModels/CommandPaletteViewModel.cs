using System.Collections.ObjectModel;
using System.Windows.Input;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

public class CommandPaletteItem : ViewModelBase
{
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string IconKey { get; set; } = "Icon_Default";
    public ICommand Command { get; set; } = null!;
}

public class CommandPaletteViewModel : ViewModelBase
{
    private string _searchText = string.Empty;
    private ObservableCollection<CommandPaletteItem> _filteredItems = new();
    private readonly List<CommandPaletteItem> _allItems = new();
    private bool _isVisible;

    private CommandPaletteItem? _selectedItem;

    public CommandPaletteViewModel()
    {
        CloseCommand = new RelayCommand(() => IsVisible = false);
        MoveSelectionUpCommand = new RelayCommand(MoveSelectionUp);
        MoveSelectionDownCommand = new RelayCommand(MoveSelectionDown);
        ExecuteSelectedCommand = new RelayCommand(ExecuteSelected);
    }

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                FilterItems();
            }
        }
    }

    public ObservableCollection<CommandPaletteItem> FilteredItems
    {
        get => _filteredItems;
        private set => SetProperty(ref _filteredItems, value);
    }

    public CommandPaletteItem? SelectedItem
    {
        get => _selectedItem;
        set => SetProperty(ref _selectedItem, value);
    }

    public ICommand CloseCommand { get; }
    public ICommand MoveSelectionUpCommand { get; }
    public ICommand MoveSelectionDownCommand { get; }
    public ICommand ExecuteSelectedCommand { get; }

    public void Initialize(IEnumerable<CommandPaletteItem> items)
    {
        _allItems.Clear();
        _allItems.AddRange(items);
        SearchText = string.Empty;
        FilterItems();
        if (FilteredItems.Any())
        {
            SelectedItem = FilteredItems.First();
        }
    }

    private void MoveSelectionUp()
    {
        if (SelectedItem == null || !FilteredItems.Any())
        {
            return;
        }

        int index = FilteredItems.IndexOf(SelectedItem);
        if (index > 0)
        {
            SelectedItem = FilteredItems[index - 1];
        }
    }

    private void MoveSelectionDown()
    {
        if (SelectedItem == null || !FilteredItems.Any())
        {
            return;
        }

        int index = FilteredItems.IndexOf(SelectedItem);
        if (index < FilteredItems.Count - 1)
        {
            SelectedItem = FilteredItems[index + 1];
        }
    }

    private void ExecuteSelected()
    {
        if (SelectedItem != null)
        {
            SelectedItem.Command?.Execute(null);
            IsVisible = false;
        }
    }

    private void FilterItems()
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            FilteredItems = new ObservableCollection<CommandPaletteItem>(_allItems);
        }
        else
        {
            var filtered = _allItems.Where(i =>
                i.Title.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                i.Subtitle.Contains(SearchText, StringComparison.OrdinalIgnoreCase));
            FilteredItems = new ObservableCollection<CommandPaletteItem>(filtered);
        }

        if (FilteredItems.Any())
        {
            SelectedItem = FilteredItems.First();
        }
        else
        {
            SelectedItem = null;
        }
    }
}
