// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: IconPickerViewModel.cs
// Layer: Presentation
// Responsibility: ViewModel for the icon selection dialog.
//                 Displays built-in icons by category + user-imported icons.
// =====================================================================

using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

public sealed class IconPickerViewModel : ViewModelBase
{
    private readonly IIconService _iconService;
    private readonly ISessionRepository _sessionRepository;
    private string? _selectedIconKey;
    private string _selectedCategory = "Custom";
    private string _searchText = string.Empty;
    private IconItemViewModel? _hoveredIcon;

    public IconPickerViewModel(IIconService iconService, ISessionRepository sessionRepository)
    {
        _iconService = iconService ?? throw new ArgumentNullException(nameof(iconService));
        _sessionRepository = sessionRepository ?? throw new ArgumentNullException(nameof(sessionRepository));

        AllIcons = new ObservableCollection<IconItemViewModel>();
        FilteredIcons = new ObservableCollection<IconItemViewModel>();
        Categories = new ObservableCollection<string>();

        SelectCommand = new RelayCommand<string>(key =>
        {
            if (!string.IsNullOrEmpty(key))
            {
                SelectedIconKey = key;
                CloseRequested?.Invoke(true);
            }
        });
        OkCommand = new RelayCommand(
            () => CloseRequested?.Invoke(true),
            () => !string.IsNullOrEmpty(SelectedIconKey)
        );
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(false));
        BrowseCommand = new AsyncRelayCommand(BrowseCustomIconAsync);
        FilterByCategoryCommand = new RelayCommand<string>(FilterByCategory);
    }

    // ─────────────────────────────────────────────────────────────────
    // Collections
    // ─────────────────────────────────────────────────────────────────

    public ObservableCollection<IconItemViewModel> AllIcons { get; }
    public ObservableCollection<IconItemViewModel> FilteredIcons { get; }
    public ObservableCollection<string> Categories { get; }

    // ─────────────────────────────────────────────────────────────────
    // State
    // ─────────────────────────────────────────────────────────────────

    public string? SelectedIconKey
    {
        get => _selectedIconKey;
        set
        {
            if (SetProperty(ref _selectedIconKey, value))
            {
                foreach (var icon in AllIcons)
                {
                    icon.IsSelected = (icon.Key == value);
                }
                RelayCommand.RaiseCanExecuteChanged();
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

    public IconItemViewModel? HoveredIcon
    {
        get => _hoveredIcon;
        set => SetProperty(ref _hoveredIcon, value);
    }

    // ─────────────────────────────────────────────────────────────────
    // Commands
    // ─────────────────────────────────────────────────────────────────

    public ICommand SelectCommand { get; }
    public ICommand OkCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand BrowseCommand { get; }
    public ICommand FilterByCategoryCommand { get; }

    // ─────────────────────────────────────────────────────────────────
    // Events
    // ─────────────────────────────────────────────────────────────────

    public event Action<bool>? CloseRequested;
    public event Action? BrowseRequested;

    // ─────────────────────────────────────────────────────────────────
    // Initialization
    // ─────────────────────────────────────────────────────────────────

    public async Task InitializeAsync()
    {
        string previousCategory = _selectedCategory;
        AllIcons.Clear();
        Categories.Clear();

        // 1. Ajouter d'abord la catégorie "Custom" en première position, puis "All" et les autres catégories
        Categories.Add("Custom");
        Categories.Add("All");

        // 2. Charger en premier les icônes personnalisées de l'utilisateur
        try
        {
            var userKeys = await _iconService.GetAvailableIconsAsync();

            foreach (var key in userKeys)
            {
                if (key.StartsWith("user:"))
                {
                    string path = await _iconService.GetIconPathAsync(key);
                    string name = key.Substring(5);

                    // Build BitmapImage once here, freeze it for thread-safety
                    ImageSource? bitmap = null;
                    if (System.IO.File.Exists(path))
                    {
                        try
                        {
                            var bmp = new System.Windows.Media.Imaging.BitmapImage();
                            bmp.BeginInit();
                            bmp.UriSource = new Uri(path, UriKind.Absolute);
                            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                            bmp.DecodePixelWidth = 64;
                            bmp.EndInit();
                            bmp.Freeze();
                            bitmap = bmp;
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Failed to load custom icon image: {ex.Message}");
                        }
                    }

                    AllIcons.Add(new IconItemViewModel
                    {
                        Key = key,
                        DisplayName = name,
                        Category = "Custom",
                        UserIconPath = path,
                        DisplayImage = bitmap,
                        IsBuiltIn = false
                    });
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load custom user icons: {ex.Message}");
        }

        // 3. Charger ensuite les icônes intégrées
        foreach (var category in IconRegistry.Categories)
        {
            Categories.Add(category);

            foreach (var entry in IconRegistry.GetByCategory(category))
            {
                var image = System.Windows.Application.Current?.TryFindResource(entry.ResourceKey) as ImageSource;
                AllIcons.Add(new IconItemViewModel
                {
                    Key = entry.Key,
                    DisplayName = entry.DisplayName,
                    Category = entry.Category,
                    IconImage = image,
                    DisplayImage = image,      // Pre-computed once — no repeated allocation
                    IsBuiltIn = true
                });
            }
        }

        _selectedCategory = "Custom";
        OnPropertyChanged(nameof(SelectedCategory));

        ApplyFilter();
    }

    // ─────────────────────────────────────────────────────────────────
    // Filtering
    // ─────────────────────────────────────────────────────────────────

    private void ApplyFilter()
    {
        FilteredIcons.Clear();

        foreach (var icon in AllIcons)
        {
            bool matchesCategory = _selectedCategory == "All" ||
                                   string.Equals(icon.Category, _selectedCategory, StringComparison.OrdinalIgnoreCase);

            bool matchesSearch = string.IsNullOrWhiteSpace(_searchText) ||
                                 icon.DisplayName.Contains(_searchText, StringComparison.OrdinalIgnoreCase) ||
                                 icon.Key.Contains(_searchText, StringComparison.OrdinalIgnoreCase);

            if (matchesCategory && matchesSearch)
            {
                FilteredIcons.Add(icon);
            }
        }
    }

    private void FilterByCategory(string? category)
    {
        SelectedCategory = category ?? "All";
    }

    // ─────────────────────────────────────────────────────────────────
    // Custom Icon Management
    // ─────────────────────────────────────────────────────────────────

    private async Task BrowseCustomIconAsync()
    {
        BrowseRequested?.Invoke();
        await Task.CompletedTask;
    }

    public async Task AddCustomIconAsync(string filePath)
    {
        try
        {
            string newKey = await _iconService.RegisterUserIconAsync(filePath);
            string path = await _iconService.GetIconPathAsync(newKey);
            string name = newKey.StartsWith("user:") ? newKey.Substring(5) : newKey;

            // Build the BitmapImage once, freeze for thread-safety
            ImageSource? bitmap = null;
            if (System.IO.File.Exists(path))
            {
                try
                {
                    var bmp = new System.Windows.Media.Imaging.BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(path, UriKind.Absolute);
                    bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 64;
                    bmp.EndInit();
                    bmp.Freeze();
                    bitmap = bmp;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to load registered custom icon image: {ex.Message}");
                }
            }

            var newIcon = new IconItemViewModel
            {
                Key = newKey,
                DisplayName = name,
                Category = "Custom",
                UserIconPath = path,
                DisplayImage = bitmap,
                IsBuiltIn = false
            };

            AllIcons.Add(newIcon);

            if (!Categories.Contains("Custom"))
            {
                Categories.Add("Custom");
            }

            // Select the newly added icon
            SelectedIconKey = newKey;
            CloseRequested?.Invoke(true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to add custom icon: {ex.Message}");
        }
    }

    public async Task RenameCustomIconAsync(string key, string newName)
    {
        try
        {
            await _iconService.RenameUserIconAsync(key, newName);
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to rename custom icon: {ex.Message}");
            throw;
        }
    }

    public async Task DeleteCustomIconAsync(string key)
    {
        try
        {
            await _iconService.DeleteUserIconAsync(key);
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to delete custom icon: {ex.Message}");
            throw;
        }
    }

    public async Task<bool> IsIconInUseAsync(string iconKey)
    {
        // Check sessions
        try
        {
            var sessions = await _sessionRepository.GetAllAsync(decryptOptions: false);
            if (sessions.Any(s => string.Equals(s.IconKey, iconKey, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error checking sessions for icon use: {ex.Message}");
        }

        // Check folders
        try
        {
            string path = NexusTerm.Domain.Common.AppDataPaths.FoldersFilePath;
            if (System.IO.File.Exists(path))
            {
                string json = await System.IO.File.ReadAllTextAsync(path);
                var folders = System.Text.Json.JsonSerializer.Deserialize<List<FolderMetadataDto>>(json);
                if (folders != null && folders.Exists(f => string.Equals(f.IconKey, iconKey, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error checking folders for icon use: {ex.Message}");
        }

        return false;
    }

    private class FolderMetadataDto
    {
        public string Path { get; set; } = "";
        public string IconKey { get; set; } = "";
    }
}

/// <summary>
/// Represents one icon in the picker grid.
/// </summary>
public sealed class IconItemViewModel : ViewModelBase
{
    private bool _isHovered;
    private bool _isSelected;

    /// <summary>The icon key (e.g. "proto:ssh", "folder:linux", "user:myicon").</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>Human-readable display name.</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Category (Protocols, Folders, Devices, Status, Custom).</summary>
    public string Category { get; init; } = string.Empty;

    /// <summary>The resolved DrawingImage for built-in icons.</summary>
    public ImageSource? IconImage { get; init; }

    /// <summary>The file path for user-imported icons.</summary>
    public string? UserIconPath { get; init; }

    /// <summary>Whether this is a built-in icon (true) or user-imported (false).</summary>
    public bool IsBuiltIn { get; init; } = true;

    /// <summary>
    /// Precomputed, frozen ImageSource ready for display.
    /// Set once during InitializeAsync — never recomputed.
    /// </summary>
    public ImageSource? DisplayImage { get; set; }

    public bool IsHovered
    {
        get => _isHovered;
        set => SetProperty(ref _isHovered, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
