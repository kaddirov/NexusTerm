using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace NexusTerm.Presentation.Views;

public class StringContainsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string content && parameter is string search)
        {
            return content.Contains(search, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Code-behind for CredentialManagerView.
/// </summary>
public partial class CredentialManagerView : System.Windows.Controls.UserControl
{
    private System.Windows.Threading.DispatcherTimer? _copyToastTimer;

    public CredentialManagerView()
    {
        InitializeComponent();
        Unloaded += (_, _) => _copyToastTimer?.Stop();
    }

    private async void PasswordTextBlock_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2)
        {
            return;
        }

        if (sender is FrameworkElement fe && fe.DataContext is ViewModels.CredentialItemViewModel item)
        {
            e.Handled = true;
            try
            {
                string password = await item.GetPlaintextPasswordAsync();
                if (!string.IsNullOrEmpty(password) && await TrySetClipboardTextAsync(password))
                {
                    ShowCopyToast();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Password copy failed: {ex.Message}");
            }
        }
    }

    private static async Task<bool> TrySetClipboardTextAsync(string text)
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch (System.Runtime.InteropServices.COMException) when (i < 4)
            {
                await Task.Delay(50);
            }
            catch
            {
                return false;
            }
        }
        return false;
    }

    private void ShowCopyToast()
    {
        CopyToastBorder.Visibility = Visibility.Visible;
        _copyToastTimer ??= new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _copyToastTimer.Stop();
        _copyToastTimer.Tick -= CopyToastTimer_Tick;
        _copyToastTimer.Tick += CopyToastTimer_Tick;
        _copyToastTimer.Start();
    }

    private void CopyToastTimer_Tick(object? sender, EventArgs e)
    {
        _copyToastTimer?.Stop();
        CopyToastBorder.Visibility = Visibility.Collapsed;
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            Window.GetWindow(this)?.DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Window.GetWindow(this)?.Close();
    }

    /// <summary>
    /// Deselects the current row when clicking on an empty area of the DataGrid.
    /// </summary>
    private void DataGrid_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid)
        {
            // Hit-test the click target to see if we clicked on a row or empty space
            var hit = e.OriginalSource as DependencyObject;
            while (hit != null && hit != grid)
            {
                if (hit is DataGridRow)
                {
                    // Clicked on a row — normal selection behavior
                    return;
                }
                hit = System.Windows.Media.VisualTreeHelper.GetParent(hit);
            }
            // Clicked on empty space — clear selection
            grid.SelectedItem = null;
        }
    }
}
