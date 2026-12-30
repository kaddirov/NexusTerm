using System.Windows;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

public partial class AuditLogWindow : Window
{
    private readonly AuditLogViewModel _viewModel;
    private readonly CancellationTokenSource _loadCts = new();

    public AuditLogWindow(AuditLogViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = _viewModel;

        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.LoadAsync(verifyIntegrity: false, _loadCts.Token).ConfigureAwait(true);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _loadCts.Cancel();
        _loadCts.Dispose();
    }
}
