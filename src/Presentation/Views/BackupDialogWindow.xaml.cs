using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

public partial class BackupDialogWindow : Window
{
    private readonly BackupDialogViewModel _viewModel;

    public BackupDialogWindow(BackupDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        _viewModel.CloseRequested += () => Close();
    }

    private void MasterPassBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox pb)
        {
            _viewModel.Password = pb.Password;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, MouseButtonEventArgs e)
    {
        Close();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ConfirmCommand.Execute(null);
    }
}
