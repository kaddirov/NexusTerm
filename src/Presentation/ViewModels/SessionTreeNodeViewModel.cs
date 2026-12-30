// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: SessionTreeNodeViewModel.cs
// Layer: Presentation
// Responsibility: ViewModel for a tree node (folder or session leaf)
//                 in the session sidebar.
// =====================================================================

using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using NexusTerm.Domain.Enums;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// Represents a node in the session tree. Can be either a folder (containing children)
/// or a session leaf (pointing to an actual saved session).
/// </summary>
public sealed class SessionTreeNodeViewModel : ViewModelBase
{
    private string _name;
    private string _iconKey;
    private bool _isExpanded;
    private bool _isSelected;
    private bool _isEditing;
    private string _editName = string.Empty;
    private bool _isVisible = true;
    private int _depth;
    private bool _isDragOver;
    private DragDropPosition? _dragOverPosition;

    /// <summary>
    /// Indique si un élément est en train d'être glissé au-dessus de ce nœud.
    /// </summary>
    public bool IsDragOver
    {
        get => _isDragOver;
        set => SetProperty(ref _isDragOver, value);
    }

    /// <summary>
    /// Indique la position de dépôt ciblée (Before, After, Inside) par rapport à ce nœud.
    /// </summary>
    public DragDropPosition? DragOverPosition
    {
        get => _dragOverPosition;
        set => SetProperty(ref _dragOverPosition, value);
    }

    private bool _isConnected;
    /// <summary>
    /// Gets or sets a value indicating whether the session represented by this node is currently active/connected.
    /// </summary>
    public bool IsConnected
    {
        get => _isConnected;
        set => SetProperty(ref _isConnected, value);
    }

    private string? _tabColor;
    /// <summary>
    /// Optional hex color accent for this node (e.g. "#ef4444" for PROD, "#22c55e" for DEV).
    /// </summary>
    public string? TabColor
    {
        get => _tabColor;
        set
        {
            if (SetProperty(ref _tabColor, value))
            {
                OnPropertyChanged(nameof(HasTabColor));
            }
        }
    }

    public bool HasTabColor => !string.IsNullOrWhiteSpace(_tabColor);

    private string _environmentBadge = string.Empty;
    /// <summary>
    /// Optional environment badge label for this node (e.g. "PROD", "DEV", "STAGING").
    /// </summary>
    public string EnvironmentBadge
    {
        get => _environmentBadge;
        set
        {
            if (SetProperty(ref _environmentBadge, value))
            {
                OnPropertyChanged(nameof(HasEnvironmentBadge));
            }
        }
    }

    public bool HasEnvironmentBadge => !string.IsNullOrWhiteSpace(_environmentBadge);

    /// <summary>
    /// Gets or sets the indentation depth of this node for flat list rendering.
    /// </summary>
    public int Depth
    {
        get => _depth;
        set => SetProperty(ref _depth, value);
    }

    private bool[] _ancestorHasNext = Array.Empty<bool>();
    private bool _hasNext;

    /// <summary>
    /// For each ancestor level i, indicates whether that ancestor has a sibling following it.
    /// </summary>
    public bool[] AncestorHasNext
    {
        get => _ancestorHasNext;
        set => SetProperty(ref _ancestorHasNext, value);
    }

    /// <summary>
    /// Indicates whether this node itself has a sibling following it.
    /// </summary>
    public bool HasNext
    {
        get => _hasNext;
        set => SetProperty(ref _hasNext, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether this node is visible in the tree.
    /// Used for search filtering.
    /// </summary>
    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    /// <summary>
    /// Creates a FOLDER node.
    /// </summary>
    public SessionTreeNodeViewModel(string name, string folderPath, string iconKey = "folder:default")
    {
        _name = name;
        _iconKey = iconKey;
        FolderPath = folderPath;
        IsFolder = true;
        Children = new ObservableCollection<SessionTreeNodeViewModel>();
    }

    /// <summary>
    /// Creates a SESSION LEAF node.
    /// </summary>
    public SessionTreeNodeViewModel(Guid sessionId, string name, string iconKey, string host, ProtocolType protocol, int port)
    {
        _name = name;
        _iconKey = iconKey;
        SessionId = sessionId;
        Host = host;
        Protocol = protocol;
        Port = port;
        IsFolder = false;
        Children = new ObservableCollection<SessionTreeNodeViewModel>();
    }

    // ─────────────────────────────────────────────────────────────────
    // Identity
    // ─────────────────────────────────────────────────────────────────

    /// <summary>True if this node represents a folder (not a session).</summary>
    public bool IsFolder { get; }

    /// <summary>True if this node represents a session leaf.</summary>
    public bool IsSession => !IsFolder;

    /// <summary>Session ID (only valid for session leaves).</summary>
    public Guid SessionId { get; }

    /// <summary>Full path of this folder in the tree (e.g. "02-WINDOWS/BACKUP").</summary>
    public string FolderPath { get; set; } = string.Empty;

    // ─────────────────────────────────────────────────────────────────
    // Display Properties
    // ─────────────────────────────────────────────────────────────────

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>
    /// The icon key (e.g. "proto:ssh", "folder:linux") used to look up
    /// the DrawingImage from the IconLibrary ResourceDictionary.
    /// </summary>
    public string IconKey
    {
        get => _iconKey;
        set
        {
            if (SetProperty(ref _iconKey, value))
            {
                // Invalidate the cached image so the new key is resolved
                _iconImageCached = false;
                _cachedIconImage = null;
                OnPropertyChanged(nameof(IconImage));
            }
        }
    }

    /// <summary>
    /// Resolved image source — computed once and cached to avoid per-render blocking calls.
    /// </summary>
    private ImageSource? _cachedIconImage;
    private bool _iconImageCached = false;

    public ImageSource? IconImage
    {
        get
        {
            if (_iconImageCached)
            {
                return _cachedIconImage;
            }

            string effectiveKey = _iconKey;
            if (IsFolder && _iconKey == "folder:default" && IsExpanded)
            {
                effectiveKey = "folder:open";
            }

            _iconImageCached = true;
            _cachedIconImage = ResolveIconImage(effectiveKey);
            return _cachedIconImage;
        }
    }

    private static readonly Dictionary<string, ImageSource?> _iconImageCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _iconImageCacheLock = new();

    public static void InvalidateIconCache(string? iconKey = null)
    {
        lock (_iconImageCacheLock)
        {
            if (string.IsNullOrEmpty(iconKey))
            {
                _iconImageCache.Clear();
            }
            else
            {
                _iconImageCache.Remove(iconKey);
            }
        }
    }

    /// <summary>
    /// Synchronously resolve the icon key to an ImageSource.
    /// Must be called on the UI thread (for TryFindResource).
    /// Does NOT block for async IO — user icons fall back to default if not already loaded.
    /// </summary>
    public static ImageSource? ResolveIconImage(string iconKey)
    {
        if (string.IsNullOrWhiteSpace(iconKey))
        {
            return null;
        }

        lock (_iconImageCacheLock)
        {
            if (_iconImageCache.TryGetValue(iconKey, out var cachedImage))
            {
                return cachedImage;
            }
        }

        ImageSource? resolved = null;

        // Built-in icon from registry (XAML DrawingImage resource)
        var entry = IconRegistry.FindByKey(iconKey);
        if (entry != null)
        {
            resolved = System.Windows.Application.Current?.TryFindResource(entry.ResourceKey) as ImageSource;
        }
        else if (iconKey.StartsWith("user:"))
        {
            try
            {
                string rawName = iconKey.Substring(5);
                string iconsDir = NexusTerm.Domain.Common.AppDataPaths.IconsDirectory;

                // 1. Essai direct si rawName contient déjà une extension valide ou est un nom de fichier exact
                string directPath = System.IO.Path.Combine(iconsDir, rawName);
                if (System.IO.File.Exists(directPath))
                {
                    resolved = LoadBitmapFromFile(directPath);
                }
                else
                {
                    // 2. Recherche avec extensions habituelles
                    string[] extensions = { ".png", ".jpg", ".jpeg", ".ico", ".bmp" };
                    foreach (var ext in extensions)
                    {
                        string fullPath = System.IO.Path.Combine(iconsDir, rawName + ext);
                        if (System.IO.File.Exists(fullPath))
                        {
                            resolved = LoadBitmapFromFile(fullPath);
                            break;
                        }
                    }

                    // 3. Si non trouvé, recherche insensible aux extensions dans le dossier
                    if (resolved == null && System.IO.Directory.Exists(iconsDir))
                    {
                        var matchingFiles = System.IO.Directory.GetFiles(iconsDir, $"{rawName}.*");
                        var matchingFile = Array.Find(matchingFiles, f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                                                                          f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                                                          f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                                                                          f.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ||
                                                                          f.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase));
                        if (matchingFile != null)
                        {
                            resolved = LoadBitmapFromFile(matchingFile);
                        }
                    }
                }
            }
            catch
            {
                // Fall through to default
            }
        }

        // Fallback to generic connection icon
        if (resolved == null)
        {
            resolved = System.Windows.Application.Current?.TryFindResource("Icon_Connection") as ImageSource;
        }

        if (resolved != null)
        {
            lock (_iconImageCacheLock)
            {
                _iconImageCache[iconKey] = resolved;
            }
        }

        return resolved;
    }

    private static ImageSource? LoadBitmapFromFile(string filePath)
    {
        try
        {
            var bitmap = new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(filePath, UriKind.Absolute);
            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 32;
            bitmap.EndInit();
            bitmap.Freeze(); // Thread-safe
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    public string Host { get; set; } = string.Empty;
    public ProtocolType Protocol { get; set; }
    public int Port { get; set; }

    public string ConnectionInfo => IsFolder
        ? $"Dossier : {Name}"
        : $"{Protocol} : {Host}:{Port}";

    // ─────────────────────────────────────────────────────────────────
    // Tree State
    // ─────────────────────────────────────────────────────────────────

    public ObservableCollection<SessionTreeNodeViewModel> Children { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value) && IsFolder)
            {
                // Invalidate the cache to force redraw of the icon if using default folder icons
                if (_iconKey == "folder:default" || _iconKey == "folder:open")
                {
                    _iconImageCached = false;
                    _cachedIconImage = null;
                }
                OnPropertyChanged(nameof(IconImage));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (SetProperty(ref _isEditing, value) && value)
            {
                EditName = Name;
            }
        }
    }

    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value);
    }

    // ─────────────────────────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────────────────────────


    /// <summary>
    /// Gets the icon key for a protocol (using the new icon registry).
    /// </summary>
    public static string GetProtocolIconKey(ProtocolType protocol)
    {
        return IconRegistry.GetProtocolIconKey(protocol);
    }

    /// <summary>
    /// Gets a folder icon key based on folder name heuristics.
    /// </summary>
    public static string GetFolderIconKey(string folderName)
    {
        return IconRegistry.GetFolderIconKey(folderName);
    }
}
