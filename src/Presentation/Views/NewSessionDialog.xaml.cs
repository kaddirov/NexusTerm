using System;
using System.Windows;
using System.Windows.Input;
using NexusTerm.Presentation.ViewModels;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.Views;

/// <summary>
/// Interaction logic for NewSessionDialog.xaml
/// </summary>
public partial class NewSessionDialog : Window
{
    private readonly IEventAggregator _eventAggregator;

    public NewSessionDialog(NewSessionViewModel viewModel, IEventAggregator eventAggregator)
    {
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));
        InitializeComponent();
        DataContext = viewModel;

        _eventAggregator.Subscribe<CloseNewSessionMessage>(this, msg => OnCloseRequested(msg.DialogResult));
        _eventAggregator.Subscribe<ShowAddCredentialMessage>(this, msg => ShowAddCredentialDialog(msg.ViewModel));

        // Load credentials for the default protocol
        Loaded += async (_, _) => await viewModel.LoadMatchingCredentialsAsync();

        Closed += (_, _) => _eventAggregator.Unsubscribe(this);
    }

    private void ShowAddCredentialDialog(AddCredentialViewModel vm)
    {
        var dialog = new AddCredentialDialog
        {
            DataContext = vm,
            Owner = this
        };
        vm.ReloadBindings();
        dialog.ShowDialog();
    }

    private void OnCloseRequested(bool result)
    {
        DialogResult = result;
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    private void CloseButton_Click(object sender, MouseButtonEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void PortTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        // Only allow digits
        e.Handled = !char.IsDigit(e.Text, 0);
    }

    private void BaudRatePresetButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.DataContext is int baudRate)
        {
            if (DataContext is NewSessionViewModel vm)
            {
                vm.SerialBaudRate = baudRate;
            }
            BaudRateDropdownBtn.IsChecked = false;
        }
    }
}
