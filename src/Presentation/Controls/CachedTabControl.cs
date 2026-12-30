// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// ======================================================================
// File: CachedTabControl.cs
// Layer: Presentation / Controls
// Responsibility: A TabControl that keeps all tab content alive in the
//                 visual tree, preventing SSH terminal output from being
//                 cleared when switching between tabs.
// ======================================================================

using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NexusTerm.Presentation.Controls;

/// <summary>
/// Controls how open tab presenters are arranged inside <see cref="CachedTabControl"/>.
/// </summary>
public enum TabSplitMode
{
    Single,
    Horizontal,
    Vertical,
    Grid
}

/// <summary>
/// A WPF TabControl that caches the visual tree of every tab
/// instead of destroying and recreating it on each selection change.
/// Each tab's ContentPresenter is created once and simply shown or
/// hidden via Visibility to preserve the terminal state.
/// </summary>
public sealed class CachedTabControl : System.Windows.Controls.TabControl
{
    /// <summary>Identifies the <see cref="SplitMode"/> dependency property.</summary>
    public static readonly DependencyProperty SplitModeProperty =
        DependencyProperty.Register(
            nameof(SplitMode),
            typeof(TabSplitMode),
            typeof(CachedTabControl),
            new PropertyMetadata(TabSplitMode.Single, OnSplitModeChanged));

    /// <summary>Gets or sets the pane layout mode for open tabs.</summary>
    public TabSplitMode SplitMode
    {
        get => (TabSplitMode)GetValue(SplitModeProperty);
        set => SetValue(SplitModeProperty, value);
    }

    private static void OnSplitModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CachedTabControl control)
        {
            control.UpdateVisibility();
        }
    }

    private readonly Dictionary<object, System.Windows.Controls.ContentPresenter> _cache = new();
    private System.Windows.Controls.Grid? _contentGrid;
    private System.Windows.Point _dragStartPoint;
    private System.Windows.Controls.TabItem? _draggedTab;

    public CachedTabControl() : base()
    {
        AllowDrop = true;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _contentGrid = new System.Windows.Controls.Grid();

        // Find the default content host and replace it with our caching Grid.
        // In the standard WPF TabControl template, PART_SelectedContentHost
        // is inside a Border (Decorator), not a Panel.
        var contentHost = GetTemplateChild("PART_SelectedContentHost") as FrameworkElement;
        if (contentHost != null)
        {
            var parent = System.Windows.Media.VisualTreeHelper.GetParent(contentHost);
            if (parent is System.Windows.Controls.Panel panel)
            {
                int idx = panel.Children.IndexOf(contentHost);
                panel.Children.Remove(contentHost);
                panel.Children.Insert(idx, _contentGrid);
            }
            else if (parent is System.Windows.Controls.Decorator decorator)
            {
                decorator.Child = _contentGrid;
            }
        }

        // Listen for when containers are actually generated (items from
        // ItemsSource binding may not have containers ready immediately).
        ItemContainerGenerator.StatusChanged += OnGeneratorStatusChanged;

        RefreshAll();
    }

    private void OnGeneratorStatusChanged(object? sender, EventArgs e)
    {
        if (ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
        {
            RefreshAll();
        }
    }

    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(e);

        // When items are removed, clean up stale cache entries immediately.
        if (e.Action == NotifyCollectionChangedAction.Remove ||
            e.Action == NotifyCollectionChangedAction.Replace ||
            e.Action == NotifyCollectionChangedAction.Reset)
        {
            CleanStaleEntries();
        }

        RefreshAll();
    }

    protected override void OnSelectionChanged(System.Windows.Controls.SelectionChangedEventArgs e)
    {
        base.OnSelectionChanged(e);
        UpdateVisibility();
    }

    // ─────────────────────────────────────────────────────────────────
    // Private helpers
    // ─────────────────────────────────────────────────────────────────

    private void RefreshAll()
    {
        if (_contentGrid == null)
        {
            return;
        }

        foreach (var rawItem in Items)
        {
            if (_cache.ContainsKey(rawItem))
            {
                continue;
            }

            var tabItem = ItemContainerGenerator.ContainerFromItem(rawItem)
                as System.Windows.Controls.TabItem;
            if (tabItem == null)
            {
                continue; // Container not generated yet
            }

            var template = tabItem.ContentTemplate ?? ContentTemplate;

            var presenter = new System.Windows.Controls.ContentPresenter
            {
                Content = rawItem,
                ContentTemplate = template,
                ContentTemplateSelector = tabItem.ContentTemplateSelector ?? ContentTemplateSelector,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
                Visibility = System.Windows.Visibility.Collapsed,
            };

            _cache[rawItem] = presenter;
            _contentGrid.Children.Add(presenter);
        }

        UpdateVisibility();
    }

    private void CleanStaleEntries()
    {
        if (_contentGrid == null)
        {
            return;
        }

        var currentItems = new HashSet<object>(Items.Cast<object>());
        var stale = _cache.Keys.Where(k => !currentItems.Contains(k)).ToList();

        foreach (var key in stale)
        {
            var presenter = _cache[key];

            // Traverse visual tree to find SessionHostControl and dispose it (freeing WebView2 and other resources).
            // Unmanaged memory is released here deterministically — no forced GC.Collect needed:
            // forced Gen2 collections paused the UI thread for no benefit.
            DisposeVisualChildren(presenter);

            _contentGrid.Children.Remove(presenter);
            _cache.Remove(key);
        }
    }

    private void DisposeVisualChildren(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is SessionHostControl shc)
            {
                shc.DisposeHost();
            }
            else
            {
                DisposeVisualChildren(child);
            }
        }
    }

    private void UpdateVisibility()
    {
        if (_contentGrid == null)
        {
            return;
        }

        var selected = SelectedItem;
        _contentGrid.RowDefinitions.Clear();
        _contentGrid.ColumnDefinitions.Clear();

        if (SplitMode == TabSplitMode.Single)
        {
            foreach (var (item, presenter) in _cache)
            {
                bool isSelected = Equals(item, selected);
                System.Windows.Controls.Grid.SetRow(presenter, 0);
                System.Windows.Controls.Grid.SetColumn(presenter, 0);
                presenter.Margin = new Thickness(0);
                presenter.Visibility = isSelected
                    ? System.Windows.Visibility.Visible
                    : System.Windows.Visibility.Collapsed;

                if (isSelected)
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        UpdateTabActiveState(presenter, isActive: true);
                        FocusVisualChild(presenter);
                    }, System.Windows.Threading.DispatcherPriority.Input);
                }
                else
                {
                    UpdateTabActiveState(presenter, isActive: false);
                }
            }
            return;
        }

        // Split mode: show real session tabs side-by-side without re-parenting native HWNDs.
        var orderedSessions = Items.Cast<object>()
            .Where(item => _cache.ContainsKey(item) &&
                           item is NexusTerm.Presentation.ViewModels.SessionEntryViewModel s &&
                           s.Protocol != NexusTerm.Domain.Enums.ProtocolType.None)
            .ToList();

        var visibleItems = orderedSessions.Count > 0
            ? orderedSessions
            : (selected != null && _cache.ContainsKey(selected) ? new List<object> { selected } : new List<object>());

        int count = visibleItems.Count;
        int cols = SplitMode switch
        {
            TabSplitMode.Horizontal => Math.Max(1, count),
            TabSplitMode.Vertical => 1,
            TabSplitMode.Grid => Math.Max(1, (int)Math.Ceiling(Math.Sqrt(count))),
            _ => 1
        };
        int rows = Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, count) / cols));

        for (int c = 0; c < cols; c++)
        {
            _contentGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (int r = 0; r < rows; r++)
        {
            _contentGrid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        var visibleSet = new HashSet<object>(visibleItems);
        foreach (var (item, presenter) in _cache)
        {
            if (!visibleSet.Contains(item))
            {
                presenter.Visibility = System.Windows.Visibility.Collapsed;
                UpdateTabActiveState(presenter, isActive: false);
            }
        }

        for (int i = 0; i < count; i++)
        {
            var item = visibleItems[i];
            var presenter = _cache[item];
            int row = i / cols;
            int col = i % cols;
            System.Windows.Controls.Grid.SetRow(presenter, row);
            System.Windows.Controls.Grid.SetColumn(presenter, col);
            presenter.Margin = new Thickness(col > 0 ? 3 : 0, row > 0 ? 3 : 0, 0, 0);
            presenter.Visibility = System.Windows.Visibility.Visible;

            bool isFocused = Equals(item, selected);
            UpdateTabActiveState(presenter, isActive: true);
            if (isFocused)
            {
                Dispatcher.InvokeAsync(() => FocusVisualChild(presenter), System.Windows.Threading.DispatcherPriority.Input);
            }
        }
    }

    private static void UpdateTabActiveState(DependencyObject parent, bool isActive)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is SessionHostControl shc)
            {
                shc.SetTabActiveState(isActive);
                return;
            }
            else
            {
                UpdateTabActiveState(child, isActive);
            }
        }
    }

    private static void FocusVisualChild(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is SessionHostControl shc)
            {
                shc.FocusTerminal();
                return;
            }
            else
            {
                FocusVisualChild(child);
            }
        }
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);

        // Middle-click (scroll wheel click) on a tab closes it immediately
        if (e.ChangedButton == MouseButton.Middle)
        {
            var tabItem = FindAncestor<System.Windows.Controls.TabItem>((DependencyObject)e.OriginalSource);
            if (tabItem?.DataContext is NexusTerm.Presentation.ViewModels.SessionEntryViewModel sevm)
            {
                if (sevm.Protocol != NexusTerm.Domain.Enums.ProtocolType.None && sevm.CloseCommand.CanExecute(null))
                {
                    sevm.CloseCommand.Execute(null);
                    e.Handled = true;
                }
            }
        }
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        _draggedTab = null;

        var tabItem = FindAncestor<System.Windows.Controls.TabItem>((DependencyObject)e.OriginalSource);
        if (tabItem == null)
        {
            return;
        }

        // Ignore clicks on buttons (like the close tab "✕" button)
        if (FindAncestor<System.Windows.Controls.Button>((DependencyObject)e.OriginalSource) != null)
        {
            return;
        }

        // Prevent dragging the Home tab (ProtocolType.None)
        if (tabItem.DataContext is NexusTerm.Presentation.ViewModels.SessionEntryViewModel sevm &&
            sevm.Protocol == NexusTerm.Domain.Enums.ProtocolType.None)
        {
            return;
        }

        _dragStartPoint = e.GetPosition(this);
        _draggedTab = tabItem;
    }

    protected override void OnPreviewMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (e.LeftButton != MouseButtonState.Pressed || _draggedTab == null)
        {
            return;
        }

        var currentPoint = e.GetPosition(this);
        var diff = _dragStartPoint - currentPoint;

        if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            System.Windows.DragDrop.DoDragDrop(_draggedTab, _draggedTab, System.Windows.DragDropEffects.Move);
        }
    }

    protected override void OnDragEnter(System.Windows.DragEventArgs e)
    {
        base.OnDragEnter(e);
        if (_draggedTab != null)
        {
            e.Effects = System.Windows.DragDropEffects.Move;
            e.Handled = true;
        }
    }

    protected override void OnDragOver(System.Windows.DragEventArgs e)
    {
        base.OnDragOver(e);
        if (_draggedTab != null)
        {
            e.Effects = System.Windows.DragDropEffects.Move;
            e.Handled = true;
        }
        else
        {
            e.Effects = System.Windows.DragDropEffects.None;
        }
    }

    protected override void OnDrop(System.Windows.DragEventArgs e)
    {
        base.OnDrop(e);
        if (_draggedTab == null)
        {
            return;
        }

        var targetTab = FindAncestor<System.Windows.Controls.TabItem>((DependencyObject)e.OriginalSource);

        if (targetTab != null)
        {
            if (_draggedTab != targetTab)
            {
                var sourceItem = _draggedTab.DataContext ?? _draggedTab.Content;
                var targetItem = targetTab.DataContext ?? targetTab.Content;

                if (sourceItem != null && targetItem != null)
                {
                    MoveTab(sourceItem, targetItem);
                }
            }
        }
        else
        {
            // If dropped on the TabPanel (empty space in tab strip), move to the end
            var tabPanel = FindAncestor<System.Windows.Controls.Primitives.TabPanel>((DependencyObject)e.OriginalSource);
            if (tabPanel != null)
            {
                var sourceItem = _draggedTab.DataContext ?? _draggedTab.Content;
                if (sourceItem != null && ItemsSource is System.Collections.IList list)
                {
                    int oldIndex = list.IndexOf(sourceItem);
                    int newIndex = list.Count - 1;
                    if (oldIndex >= 0 && newIndex >= 0 && oldIndex != newIndex)
                    {
                        MoveTabInList(list, oldIndex, newIndex, sourceItem);
                    }
                }
            }
        }
        _draggedTab = null;
    }

    private void MoveTab(object sourceItem, object targetItem)
    {
        if (ItemsSource is System.Collections.IList list)
        {
            int oldIndex = list.IndexOf(sourceItem);
            int newIndex = list.IndexOf(targetItem);

            if (oldIndex >= 0 && newIndex >= 0 && oldIndex != newIndex)
            {
                MoveTabInList(list, oldIndex, newIndex, sourceItem);
            }
        }
    }

    private void MoveTabInList(System.Collections.IList list, int oldIndex, int newIndex, object sourceItem)
    {
        // Prevent moving the Home tab
        if (sourceItem is NexusTerm.Presentation.ViewModels.SessionEntryViewModel sevm &&
            sevm.Protocol == NexusTerm.Domain.Enums.ProtocolType.None)
        {
            return;
        }

        // Prevent other tabs from being moved to index 0 (which would push Home to index 1)
        if (newIndex == 0)
        {
            newIndex = 1;
        }

        if (oldIndex == newIndex)
        {
            return;
        }

        var moveMethod = list.GetType().GetMethod("Move", new[] { typeof(int), typeof(int) });
        if (moveMethod != null)
        {
            moveMethod.Invoke(list, new object[] { oldIndex, newIndex });
        }
        else
        {
            list.RemoveAt(oldIndex);
            list.Insert(newIndex, sourceItem);
        }
        SelectedItem = sourceItem;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current != null)
        {
            if (current is T ancestor)
            {
                return ancestor;
            }

            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
