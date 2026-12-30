using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

/// <summary>
/// Window allowing users to browse, edit, and delete learned per-OS command history entries.
/// </summary>
public partial class CommandHistoryWindow : Window
{
    private const string AllProfilesLabel = "Tous";
    private readonly TabManagerViewModel _tabManager;
    private List<HistoryEntryRow> _allRows = new();
    private readonly bool _initializing;

    public CommandHistoryWindow(TabManagerViewModel tabManager)
    {
        InitializeComponent();
        _tabManager = tabManager;
        ReloadData();
        _initializing = false;
    }

    private sealed record HistoryEntryRow(string Profile, string Command);

    private void ReloadData(string? keepProfile = null)
    {
        var snapshot = _tabManager.GetHistorySnapshot();
        _allRows = snapshot
            .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .SelectMany(kv => kv.Value.Select(cmd => new HistoryEntryRow(kv.Key, cmd)))
            .ToList();

        string? selected = keepProfile ?? ProfileFilterCombo.SelectedItem as string;
        ProfileFilterCombo.Items.Clear();
        ProfileFilterCombo.Items.Add(AllProfilesLabel);
        foreach (string profile in snapshot.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            ProfileFilterCombo.Items.Add(profile);
        }

        if (selected != null && ProfileFilterCombo.Items.Contains(selected))
        {
            ProfileFilterCombo.SelectedItem = selected;
        }
        else
        {
            ProfileFilterCombo.SelectedIndex = 0;
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string? profile = ProfileFilterCombo.SelectedItem as string;
        string query = SearchBox.Text?.Trim() ?? string.Empty;

        var filtered = _allRows.AsEnumerable();
        if (!string.IsNullOrEmpty(profile) && !string.Equals(profile, AllProfilesLabel, StringComparison.Ordinal))
        {
            filtered = filtered.Where(r => string.Equals(r.Profile, profile, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(query))
        {
            filtered = filtered.Where(r => r.Command.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        var list = filtered.ToList();
        HistoryGrid.ItemsSource = list;
        StatusText.Text = $"{list.Count} commande(s) affichée(s)";
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        bool hasSelection = HistoryGrid.SelectedItem is HistoryEntryRow;
        EditCommandBox.IsEnabled = hasSelection;
        SaveEditBtn.IsEnabled = hasSelection;
        DeleteBtn.IsEnabled = hasSelection;
    }

    private void Filter_Changed(object sender, EventArgs e)
    {
        if (!_initializing)
        {
            ApplyFilter();
        }
    }

    private void HistoryGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HistoryGrid.SelectedItem is HistoryEntryRow row)
        {
            EditCommandBox.Text = row.Command;
        }
        else
        {
            EditCommandBox.Text = string.Empty;
        }

        UpdateActionState();
    }

    private void SaveEdit_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryGrid.SelectedItem is not HistoryEntryRow row)
        {
            return;
        }

        string updated = EditCommandBox.Text.Trim();
        if (!_tabManager.UpdateHistoryCommand(row.Profile, row.Command, updated))
        {
            StatusText.Text = "Modification refusée (commande vide ou secret détecté).";
            return;
        }

        ReloadData();
        StatusText.Text = "Commande mise à jour.";
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (HistoryGrid.SelectedItem is not HistoryEntryRow row)
        {
            return;
        }

        _tabManager.DeleteHistoryCommand(row.Profile, row.Command);
        EditCommandBox.Text = string.Empty;
        ReloadData();
        StatusText.Text = "Commande supprimée.";
    }

    private void ClearProfile_Click(object sender, RoutedEventArgs e)
    {
        string? profile = ProfileFilterCombo.SelectedItem as string;
        bool isAll = string.IsNullOrEmpty(profile) || string.Equals(profile, AllProfilesLabel, StringComparison.Ordinal);
        string targetLabel = isAll ? "tout l'historique" : $"le profil '{profile}'";

        var result = System.Windows.MessageBox.Show(
            this,
            $"Voulez-vous vraiment vider {targetLabel} ?",
            "Confirmer la suppression",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        _tabManager.ClearHistoryProfile(isAll ? null : profile);
        EditCommandBox.Text = string.Empty;
        ReloadData(AllProfilesLabel);
        StatusText.Text = "Historique vidé.";
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
