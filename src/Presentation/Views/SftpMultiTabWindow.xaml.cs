using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Presentation.Views;

public partial class SftpMultiTabWindow : Window
{
    public SftpMultiTabWindow()
    {
        InitializeComponent();
        this.StateChanged += SftpMultiTabWindow_StateChanged;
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

    public void OpenFile(ISftpService sftpService, string remotePath, SecureString? password)
    {
        // 1. Check if file is already open
        var existingTab = EditorTabControl.Items.Cast<TabItem>()
            .FirstOrDefault(t => (t.Content as SftpEditorControl)?.RemotePath == remotePath);

        if (existingTab != null)
        {
            EditorTabControl.SelectedItem = existingTab;
            this.Focus();
            return;
        }

        // 2. Create new editor control
        var editor = new SftpEditorControl(sftpService, remotePath, password);
        editor.DirtyStateChanged += (s, e) => UpdateTabHeader(editor);
        
        // 3. Create new tab item
        var tabItem = new TabItem
        {
            Content = editor,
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


    private async void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is TabItem tabItem)
        {
            await TryCloseTabAsync(tabItem);
        }
    }

    private async Task<bool> TryCloseTabAsync(TabItem tabItem)
    {
        if (tabItem.Content is SftpEditorControl editor && editor.IsDirty)
        {
            var result = CustomMessageBox.Show(this, $"Le fichier '{editor.FileName}' a des modifications non enregistrées. Voulez-vous enregistrer avant de fermer ?", 
                "Modification non enregistrée", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                await editor.SaveFileAsync(); 
                EditorTabControl.Items.Remove(tabItem);
                return true;
            }
            else if (result == MessageBoxResult.No)
            {
                EditorTabControl.Items.Remove(tabItem);
                return true;
            }
            else
            {
                return false; // Cancel
            }
        }

        EditorTabControl.Items.Remove(tabItem);
        if (EditorTabControl.Items.Count == 0)
        {
            this.Hide(); 
        }
        return true;
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => this.Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        var tabs = EditorTabControl.Items.Cast<TabItem>().ToList();
        foreach (var tab in tabs)
        {
            if (tab.Content is SftpEditorControl editor && editor.IsDirty)
            {
                var result = CustomMessageBox.Show(this, $"Le fichier '{editor.FileName}' a des modifications non enregistrées. Voulez-vous enregistrer avant de fermer ?", 
                    "Modification non enregistrée", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes)
                {
                    // Synchronously wait on dispatcher or block for save on close
                    editor.SaveFileAsync().GetAwaiter().GetResult();
                    EditorTabControl.Items.Remove(tab);
                }
                else if (result == MessageBoxResult.No)
                {
                    EditorTabControl.Items.Remove(tab);
                }
                else
                {
                    e.Cancel = true;
                    return;
                }
            }
            else
            {
                EditorTabControl.Items.Remove(tab);
            }
        }
        base.OnClosing(e);
    }
}
