using System.Globalization;
using System.Windows;
using System.Windows.Input;
using NexusTerm.Application.Services;

namespace NexusTerm.Presentation.Views;

public enum DiffResolution
{
    None,
    UseRemote,
    UseLocal
}

public partial class DiffViewerWindow : Window
{
    private readonly TextDiffResult _diffResult;
    private readonly List<int> _changeRowIndices;
    private int _currentHunkIndex = -1;

    public DiffResolution Resolution { get; private set; } = DiffResolution.None;

    public DiffViewerWindow(
        string fileName,
        string remoteText,
        string localText,
        bool showConflictActions = false,
        string? metadataNote = null)
    {
        InitializeComponent();

        string displayName = string.IsNullOrWhiteSpace(fileName) ? "Fichier" : fileName;
        Title = $"Diff local / distant — {displayName}";
        FileNameText.Text = displayName;
        FileNameText.ToolTip = displayName;

        Visibility conflictVisibility = showConflictActions ? Visibility.Visible : Visibility.Collapsed;
        ConflictActionsPanel.Visibility = conflictVisibility;
        UseRemoteButton.Visibility = conflictVisibility;
        UseLocalButton.Visibility = conflictVisibility;

        _diffResult = TextDiffService.Compute(remoteText ?? string.Empty, localText ?? string.Empty);

        AddedBadgeText.Text = $"+{_diffResult.AddedCount.ToString(CultureInfo.InvariantCulture)}";
        RemovedBadgeText.Text = $"-{_diffResult.RemovedCount.ToString(CultureInfo.InvariantCulture)}";

        if (_diffResult.AddedCount == 0 && _diffResult.RemovedCount == 0)
        {
            MetadataBannerText.Text = !string.IsNullOrWhiteSpace(metadataNote)
                ? metadataNote
                : "Contenu identique (aucune différence de texte — vérifiez fin de ligne / encodage).";
            MetadataBanner.Visibility = Visibility.Visible;
        }
        else if (!string.IsNullOrWhiteSpace(metadataNote))
        {
            MetadataBannerText.Text = metadataNote;
            MetadataBanner.Visibility = Visibility.Visible;
        }

        var rows = BuildSideBySideRows(_diffResult.Lines, out _changeRowIndices);
        DiffListBox.ItemsSource = rows;

        bool hasChanges = _changeRowIndices.Count > 0;
        PrevHunkButton.IsEnabled = hasChanges;
        NextHunkButton.IsEnabled = hasChanges;

        if (hasChanges)
        {
            _currentHunkIndex = 0;
            Loaded += (_, _) => ScrollToCurrentHunk();
        }

        UpdateHunkIndicator();
    }

    private void UpdateHunkIndicator()
    {
        int total = _changeRowIndices.Count;
        int current = total == 0 || _currentHunkIndex < 0 ? 0 : _currentHunkIndex + 1;
        HunkPositionText.Text = $"{current.ToString(CultureInfo.InvariantCulture)} / {total.ToString(CultureInfo.InvariantCulture)}";
    }

    private void NavigateHunk(int delta)
    {
        int total = _changeRowIndices.Count;
        if (total == 0)
        {
            return;
        }

        _currentHunkIndex = _currentHunkIndex < 0
            ? 0
            : (_currentHunkIndex + delta + total) % total;

        UpdateHunkIndicator();
        ScrollToCurrentHunk();
    }

    private void ScrollToCurrentHunk()
    {
        if (_currentHunkIndex < 0 || _currentHunkIndex >= _changeRowIndices.Count)
        {
            return;
        }

        int lineIndex = _changeRowIndices[_currentHunkIndex];
        if (lineIndex < 0 || lineIndex >= DiffListBox.Items.Count)
        {
            return;
        }

        DiffListBox.SelectedIndex = lineIndex;
        DiffListBox.ScrollIntoView(DiffListBox.Items[lineIndex]);
    }

    private void PrevHunkButton_Click(object sender, RoutedEventArgs e)
    {
        NavigateHunk(-1);
    }

    private void NextHunkButton_Click(object sender, RoutedEventArgs e)
    {
        NavigateHunk(1);
    }

    private void UseRemoteButton_Click(object sender, RoutedEventArgs e)
    {
        Resolution = DiffResolution.UseRemote;
        DialogResult = true;
        Close();
    }

    private void UseLocalButton_Click(object sender, RoutedEventArgs e)
    {
        Resolution = DiffResolution.UseLocal;
        DialogResult = true;
        Close();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.F7)
        {
            bool reverse = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            NavigateHunk(reverse ? -1 : 1);
            e.Handled = true;
        }
    }

    internal static List<SideBySideRow> BuildSideBySideRows(IReadOnlyList<DiffLine> lines, out List<int> changeRowIndices)
    {
        var rows = new List<SideBySideRow>(lines.Count);
        var hunks = new List<int>();
        var removed = new List<DiffLine>();
        var added = new List<DiffLine>();

        void FlushBlock()
        {
            if (removed.Count == 0 && added.Count == 0)
            {
                return;
            }

            hunks.Add(rows.Count);
            int max = Math.Max(removed.Count, added.Count);
            for (int k = 0; k < max; k++)
            {
                DiffLine? l = k < removed.Count ? removed[k] : null;
                DiffLine? r = k < added.Count ? added[k] : null;
                rows.Add(new SideBySideRow(
                    l?.OldLineNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    l?.Text ?? string.Empty,
                    l != null ? "Removed" : "Empty",
                    r?.NewLineNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    r?.Text ?? string.Empty,
                    r != null ? "Added" : "Empty"));
            }

            removed.Clear();
            added.Clear();
        }

        foreach (DiffLine line in lines)
        {
            if (line.Kind == DiffLineKind.Removed)
            {
                removed.Add(line);
            }
            else if (line.Kind == DiffLineKind.Added)
            {
                added.Add(line);
            }
            else
            {
                FlushBlock();
                rows.Add(new SideBySideRow(
                    line.OldLineNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    line.Text,
                    "Unchanged",
                    line.NewLineNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    line.Text,
                    "Unchanged"));
            }
        }

        FlushBlock();
        changeRowIndices = hunks;
        return rows;
    }

    internal sealed record SideBySideRow(
        string LeftLineText,
        string LeftText,
        string LeftKind,
        string RightLineText,
        string RightText,
        string RightKind);
}
