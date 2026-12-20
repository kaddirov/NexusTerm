using System.Windows;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

public partial class CommandLibraryWindow : Window
{
    public CommandLibraryWindow(CommandLibraryViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
