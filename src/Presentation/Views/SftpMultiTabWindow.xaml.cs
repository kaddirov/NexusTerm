using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Presentation.Views;

public partial class SftpMultiTabWindow : Window
{
    private sealed record TabKey(string ConnectionKey, string RemotePath);

    private bool _allowClose;
    private bool _isClosingAsync;
    private bool _isSavingAll;
    private readonly Dictionary<SftpEditorControl, EventHandler> _dirtyHandlers = new();

    public SftpMultiTabWindow()
    {
        InitializeComponent();
        this.StateChanged += SftpMultiTabWindow_StateChanged;
        this.PreviewKeyDown += SftpMultiTabWindow_PreviewKeyDown;
    }

    private void SftpMultiTabWindow_StateChanged(object? sender, EventArgs e)
    {
        if (MaximizeIconPath != null)
        {
            if (WindowState == WindowState.Maximized)
            {
                // Restore icon (two overlapping squares)
                MaximizeIconPath.Data = System.Windows.Media.Geometry.Parse("M1,3 L7,3 L7,9 L1,9 Z M3,1 L9,1 L9,7 L7,7");
            }
            else
            {
                // Maximize icon (single square)
                MaximizeIconPath.Data = System.Windows.Media.Geometry.Parse("M1,1 L9,1 L9,9 L1,9 Z");
            }
        }
    }

    public void OpenFile(ISftpService sftpService, string remotePath, SecureString? password, string? connectionKey = null)
    {
        string? displayConnectionKey = string.IsNullOrWhiteSpace(connectionKey) ? null : connectionKey.Trim();
        string normalizedConnectionKey = displayConnectionKey
            ?? RuntimeHelpers.GetHashCode(sftpService).ToString(CultureInfo.InvariantCulture);
        var tabKey = new TabKey(normalizedConnectionKey, remotePath);

        // 1. Check if file is already open for this connection
        var existingTab = EditorTabControl.Items.Cast<TabItem>()
            .FirstOrDefault(t => t.Tag is TabKey existingKey && existingKey == tabKey);

        if (existingTab != null)
        {
            EditorTabControl.SelectedItem = existingTab;
            this.Focus();
            return;
        }

        // 2. Create new editor control
        var editor = new SftpEditorControl(sftpService, remotePath, password);
        EventHandler dirtyHandler = (s, e) => UpdateTabHeader(editor);
        _dirtyHandlers[editor] = dirtyHandler;
        editor.DirtyStateChanged += dirtyHandler;

        // 3. Create new tab item
        var tabItem = new TabItem
        {
            Content = editor,
            Tag = tabKey,
            ToolTip = displayConnectionKey == null ? editor.RemotePath : $"{displayConnectionKey} — {editor.RemotePath}",
            Style = (Style)FindResource("ClosableTabItem")
        };

        EditorTabControl.Items.Add(tabItem);
        EditorTabControl.SelectedItem = tabItem;
        UpdateTabHeader(editor);

        this.Show();
        this.Focus();
    }

    private void UpdateTabHeader(SftpEditorControl editor)
    {
        var tabItem = EditorTabControl.Items.Cast<TabItem>()
            .FirstOrDefault(t => t.Content == editor);

        if (tabItem != null)
        {
            string dirtyMark = editor.IsDirty ? "*" : "";
            tabItem.Header = $"{editor.FileName}{dirtyMark}";
        }
    }

    private async void SftpMultiTabWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            try
            {
                await SaveAllTabsAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Save all tabs failed: {ex.Message}");
            }
        }
    }

    private async Task SaveAllTabsAsync()
    {
        if (_isSavingAll)
        {
            return;
        }

        _isSavingAll = true;
        try
        {
            var dirtyEditors = EditorTabControl.Items.Cast<TabItem>()
                .Select(t => t.Content)
                .OfType<SftpEditorControl>()
                .Where(editor => editor.IsDirty)
                .ToList();

            foreach (var editor in dirtyEditors)
            {
                if (EditorTabControl.Items.Cast<TabItem>().Any(t => t.Content == editor) && editor.IsDirty)
                {
                    await editor.SaveFileAsync();
                }
            }
        }
        finally
        {
            _isSavingAll = false;
        }
    }

    private async void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is TabItem tabItem)
        {
            try
            {
                await TryCloseTabAsync(tabItem);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Close tab failed: {ex.Message}");
            }
        }
    }

    private async Task<bool> TryCloseTabAsync(TabItem tabItem)
    {
        if (tabItem.Content is SftpEditorControl editor && editor.IsDirty)
        {
            string prompt = string.Format(
                TryFindResource("Editor_Msg_UnsavedPrompt") as string ?? "Le fichier '{0}' a des modifications non enregistrées. Voulez-vous enregistrer avant de fermer ?",
                editor.FileName);
            string title = TryFindResource("Editor_Msg_UnsavedTitle") as string ?? "Modification non enregistrée";
            var result = CustomMessageBox.Show(this, prompt, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                bool saved = await editor.SaveFileAsync();
                if (!saved)
                {
                    return false;
                }
            }
            else if (result != MessageBoxResult.No)
            {
                return false; // Cancel
            }
        }

        RemoveAndDisposeTab(tabItem);
        if (EditorTabControl.Items.Count == 0)
        {
            this.Hide();
        }
        return true;
    }

    private void RemoveAndDisposeTab(TabItem tabItem)
    {
        EditorTabControl.Items.Remove(tabItem);
        if (tabItem.Content is SftpEditorControl editor)
        {
            if (_dirtyHandlers.Remove(editor, out var handler))
            {
                editor.DirtyStateChanged -= handler;
            }
            editor.Dispose();
        }
    }

    private void DisposeAllTabs()
    {
        foreach (var tab in EditorTabControl.Items.Cast<TabItem>().ToList())
        {
            RemoveAndDisposeTab(tab);
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => this.Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_allowClose)
        {
            DisposeAllTabs();
            base.OnClosing(e);
            return;
        }

        if (_isClosingAsync)
        {
            e.Cancel = true;
            return;
        }

        var tabs = EditorTabControl.Items.Cast<TabItem>().ToList();
        if (tabs.Exists(t => t.Content is SftpEditorControl editor && editor.IsDirty))
        {
            e.Cancel = true;
            _isClosingAsync = true;
            CloseTabsAsync(tabs);
            return;
        }

        DisposeAllTabs();
        base.OnClosing(e);
    }

    private async void CloseTabsAsync(List<TabItem> tabs)
    {
        try
        {
            var tabsToClose = new List<TabItem>();
            foreach (var tab in tabs)
            {
                if (tab.Content is SftpEditorControl editor && editor.IsDirty)
                {
                    string prompt = string.Format(
                        TryFindResource("Editor_Msg_UnsavedPrompt") as string ?? "Le fichier '{0}' a des modifications non enregistrées. Voulez-vous enregistrer avant de fermer ?",
                        editor.FileName);
                    string title = TryFindResource("Editor_Msg_UnsavedTitle") as string ?? "Modification non enregistrée";
                    var result = CustomMessageBox.Show(this, prompt, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);

                    if (result == MessageBoxResult.Yes)
                    {
                        bool saved = await editor.SaveFileAsync();
                        if (!saved)
                        {
                            return;
                        }
                    }
                    else if (result != MessageBoxResult.No)
                    {
                        return; // Cancel
                    }
                }

                tabsToClose.Add(tab);
            }

            foreach (var tab in tabsToClose)
            {
                RemoveAndDisposeTab(tab);
            }

            _allowClose = true;
            Close();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Close tabs failed: {ex.Message}");
        }
        finally
        {
            _isClosingAsync = false;
        }
    }
}
