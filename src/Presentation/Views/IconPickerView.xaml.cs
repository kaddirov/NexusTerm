using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

/// <summary>
/// Simplified, robust icon picker dialog.
/// All interactions are direct code-behind — no complex bindings or templates.
/// </summary>
public partial class IconPickerView : Window
{
    private readonly IconPickerViewModel _viewModel;

    public IconPickerView(IconPickerViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
        InitializeComponent();

        // Wire close event
        _viewModel.CloseRequested += (result) =>
        {
            DialogResult = result;
        };

        // Load icons AFTER the window is shown
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"IconPicker init failed: {ex}");
            CustomMessageBox.Show(this, $"Failed to load icons:\n{ex.Message}", "Icon Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ── Search ──────────────────────────────────────────────────────

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _viewModel.SearchText = SearchBox.Text;
    }

    // ── Icon selection ──────────────────────────────────────────────

    private void IconTile_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is IconItemViewModel icon)
        {
            _viewModel.SelectedIconKey = icon.Key;

            if (e.ClickCount == 2)
            {
                if (_viewModel.OkCommand.CanExecute(null))
                {
                    _viewModel.OkCommand.Execute(null);
                }
            }
        }
    }

    // ── Hover preview ───────────────────────────────────────────────

    private void IconTile_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is IconItemViewModel icon)
        {
            PreviewPanel.Visibility = Visibility.Visible;
            PreviewImage.Source = icon.DisplayImage;
            PreviewName.Text = icon.DisplayName;
            PreviewKey.Text = icon.Key;
        }
    }

    private void IconTile_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        PreviewPanel.Visibility = Visibility.Collapsed;
    }

    // ── Bottom bar buttons ──────────────────────────────────────────

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Image files (*.png;*.jpg;*.ico)|*.png;*.jpg;*.jpeg;*.ico|All files (*.*)|*.*",
            Title = "Select Custom Icon"
        };

        if (ofd.ShowDialog() == true)
        {
            try
            {
                await _viewModel.AddCustomIconAsync(ofd.FileName);
            }
            catch (Exception ex)
            {
                var fmt = TryFindResource("Icon_ImportError") as string ?? "Failed to import icon: {0}";
                var errTitle = TryFindResource("Common_Error") as string ?? "Error";
                CustomMessageBox.Show(this, string.Format(fmt, ex.Message), errTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, MouseButtonEventArgs e)
    {
        DialogResult = false;
    }

    private async void RenameIcon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem && menuItem.DataContext is IconItemViewModel icon)
        {
            var renameTitle = TryFindResource("Icon_RenameTitle") as string ?? "Rename icon";
            var renamePrompt = TryFindResource("Icon_RenamePrompt") as string ?? "New name:";
            var prompt = new PromptWindow(renameTitle, renamePrompt, icon.DisplayName)
            {
                Owner = this
            };
            if (prompt.ShowDialog() == true && !string.IsNullOrWhiteSpace(prompt.ResponseText))
            {
                try
                {
                    await _viewModel.RenameCustomIconAsync(icon.Key, prompt.ResponseText);
                }
                catch (Exception ex)
                {
                    var fmt = TryFindResource("Icon_RenameError") as string ?? "Failed to rename: {0}";
                    var errTitle = TryFindResource("Common_Error") as string ?? "Error";
                    CustomMessageBox.Show(this, string.Format(fmt, ex.Message), errTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    private async void DeleteIcon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem && menuItem.DataContext is IconItemViewModel icon)
        {
            bool inUse = await _viewModel.IsIconInUseAsync(icon.Key);
            if (inUse)
            {
                var inUseFmt = TryFindResource("Icon_InUseError") as string ?? "Cannot delete icon '{0}' because it is currently used by a session or folder.";
                var impossibleTitle = TryFindResource("Icon_ActionImpossible") as string ?? "Action not possible";
                CustomMessageBox.Show(this, string.Format(inUseFmt, icon.DisplayName), impossibleTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirmFmt = TryFindResource("Icon_DeleteConfirm") as string ?? "Do you really want to delete icon '{0}'?";
            var confirmTitle = TryFindResource("Common_Confirmation") as string ?? "Confirmation";
            var result = CustomMessageBox.Show(this, string.Format(confirmFmt, icon.DisplayName), confirmTitle, MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    await _viewModel.DeleteCustomIconAsync(icon.Key);
                }
                catch (Exception ex)
                {
                    var fmt = TryFindResource("Icon_DeleteError") as string ?? "Failed to delete: {0}";
                    var errTitle = TryFindResource("Common_Error") as string ?? "Error";
                    CustomMessageBox.Show(this, string.Format(fmt, ex.Message), errTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
