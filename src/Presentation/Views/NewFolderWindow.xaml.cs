using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

public partial class NewFolderWindow : Window
{
    private string _selectedIconKey = "folder:default";

    public NewFolderWindow(string defaultName = "Nouveau dossier")
    {
        InitializeComponent();
        InputTextBox.Text = defaultName;
        InputTextBox.SelectAll();
        InputTextBox.Focus();
        UpdateIconPreview();
    }

    public string ResponseText => InputTextBox.Text;
    public string SelectedIconKey
    {
        get => _selectedIconKey;
        private set
        {
            _selectedIconKey = value;
            UpdateIconPreview();
        }
    }

    private void UpdateIconPreview()
    {
        IconPreviewImage.Source = SessionTreeNodeViewModel.ResolveIconImage(_selectedIconKey);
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
        Close();
    }

    private void btnChooseIcon_Click(object sender, RoutedEventArgs e)
    {
        var app = System.Windows.Application.Current as App;
        if (app == null)
        {
            return;
        }

        var vmFactory = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Func<IconPickerViewModel>>(app.ServiceProvider);
        if (vmFactory == null)
        {
            return;
        }

        var pickerVm = vmFactory();
        var dialog = new IconPickerView(pickerVm)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(pickerVm.SelectedIconKey))
        {
            SelectedIconKey = pickerVm.SelectedIconKey;
        }
    }

    private void btnOk_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(InputTextBox.Text))
        {
            var msg = TryFindResource("Folder_EmptyNameError") as string ?? "Folder name cannot be empty.";
            var title = TryFindResource("Common_Validation") as string ?? "Validation";
            CustomMessageBox.Show(this, msg, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
        Close();
    }

    private void btnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
