using System;
using System.Windows;
using NexusTerm.Presentation.ViewModels;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.Views;

public partial class CredentialManagerWindow : Window
{
    private readonly CredentialManagerViewModel _viewModel;
    private readonly IEventAggregator _eventAggregator;

    public CredentialManagerWindow(CredentialManagerViewModel viewModel, IEventAggregator eventAggregator)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));
        InitializeComponent();
        
        DataContext = _viewModel;
        CredentialManager.DataContext = _viewModel;

        // Wire dialog requests via EventAggregator
        _eventAggregator.Subscribe<ShowAddCredentialMessage>(this, msg => ShowAddCredentialDialog(msg.ViewModel));

        // Load credentials on startup
        Loaded += async (_, _) => await _viewModel.LoadCredentialsAsync();
        
        // Clean up subscriptions
        Unloaded += (_, _) => _eventAggregator.Unsubscribe(this);
    }

    private void ShowAddCredentialDialog(AddCredentialViewModel vm)
    {
        var dialog = new AddCredentialDialog
        {
            DataContext = vm,
            Owner = this
        };
        // Force WPF to re-read all bound properties now that DataContext is wired up.
        // Without this, Name/Username TextBoxes may show empty when editing an existing credential
        // because PropertyChanged was fired before DataContext was assigned.
        vm.ReloadBindings();
        dialog.ShowDialog();
    }
}
