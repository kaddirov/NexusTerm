using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NexusTerm.Application.DTOs;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

public partial class SftpBrowserControl : System.Windows.Controls.UserControl
{
    private System.Windows.Point _startPoint;
    private bool _isDraggingInternal;

    public SftpBrowserControl()
    {
        InitializeComponent();
    }

    private void TransfersListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is System.Windows.Controls.ListView lv &&
            lv.SelectedItem is SftpTransferItem transfer &&
            !transfer.IsUpload &&
            !string.IsNullOrWhiteSpace(transfer.DestinationPath) &&
            System.IO.File.Exists(transfer.DestinationPath))
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(transfer.DestinationPath)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to open downloaded file: {ex.Message}");
            }
        }
    }

    private static T? FindVisualParent<T>(DependencyObject child) where T : DependencyObject
    {
        DependencyObject parentObject = VisualTreeHelper.GetParent(child);
        if (parentObject == null)
        {
            return null;
        }

        if (parentObject is T parent)
        {
            return parent;
        }

        return FindVisualParent<T>(parentObject);
    }

    private void OnListViewPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount >= 2)
        {
            _startPoint = new System.Windows.Point(-100, -100);
            return;
        }

        _startPoint = e.GetPosition(null);
        var clickedItem = FindVisualParent<System.Windows.Controls.ListViewItem>((DependencyObject)e.OriginalSource);
        if (clickedItem == null)
        {
            _startPoint = new System.Windows.Point(-100, -100);
        }
    }

    private async void OnListViewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && !_isDraggingInternal && _startPoint.X >= 0)
        {
            System.Windows.Point mousePos = e.GetPosition(null);
            System.Windows.Vector diff = _startPoint - mousePos;

            if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                if (FilesListView.SelectedItems.Count > 0 && DataContext is SftpBrowserViewModel vm)
                {
                    _isDraggingInternal = true;
                    try
                    {
                        var selectedItems = FilesListView.SelectedItems;
                        var localPaths = await vm.PrepareItemsForDragAsync(selectedItems);
                        if (localPaths != null && localPaths.Length > 0)
                        {
                            var dataObject = new System.Windows.DataObject(System.Windows.DataFormats.FileDrop, localPaths);
                            System.Windows.DragDrop.DoDragDrop(FilesListView, dataObject, System.Windows.DragDropEffects.Copy);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"DragDrop Exception: {ex}");
                    }
                    finally
                    {
                        _isDraggingInternal = false;
                    }
                }
            }
        }
    }

    private void OnListViewItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is System.Windows.Controls.ListViewItem item && item.DataContext is RemoteFileDto file)
        {
            if (DataContext is SftpBrowserViewModel vm)
            {
                if (vm.ItemDoubleClickedCommand.CanExecute(file))
                {
                    vm.ItemDoubleClickedCommand.Execute(file);
                }
            }
        }
    }

    private void OnListViewDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            e.Effects = System.Windows.DragDropEffects.None;
        }
    }

    private async void OnListViewDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            var files = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
            if (files != null && DataContext is SftpBrowserViewModel vm)
            {
                try
                {
                    await vm.UploadItemsAsync(files);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"OnListViewDrop Exception: {ex}");
                    CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"SFTP Upload error:\n{ex.Message}", "Upload Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
