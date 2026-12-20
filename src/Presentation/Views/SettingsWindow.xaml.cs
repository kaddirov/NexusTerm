using System;
using System.Windows;
using NexusTerm.Presentation.ViewModels;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.Views;

public partial class SettingsWindow : Window
{
    private readonly IEventAggregator _eventAggregator;

    public SettingsWindow(SettingsViewModel viewModel, IEventAggregator eventAggregator)
    {
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));
        InitializeComponent();
        DataContext = viewModel;

        // Close window when ViewModel requests it
        viewModel.CloseAction ??= () => Close();

        _eventAggregator.Subscribe<ShowBackupDialogMessage>(this, msg =>
        {
            var dialog = new BackupDialogWindow(msg.ViewModel);
            dialog.Owner = this;
            dialog.ShowDialog();
        });

        // Explicitly set the General tab as selected by default
        SettingsTabs.SelectedIndex = 0;

        Closed += (_, _) => _eventAggregator.Unsubscribe(this);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnManageIconsClick(object sender, RoutedEventArgs e)
    {
        var app = System.Windows.Application.Current as App;
        if (app == null) return;

        var vmFactory = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Func<IconPickerViewModel>>(app.ServiceProvider);
        if (vmFactory == null) return;

        var pickerVm = vmFactory();
        var dialog = new IconPickerView(pickerVm)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void NumericTextBox_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }

    private void NumericStep_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ButtonBase btn || btn.Tag is not string tag)
            return;

        var parts = tag.Split('|');
        if (parts.Length != 4 || DataContext is not SettingsViewModel vm)
            return;

        if (!int.TryParse(parts[0], out int delta) ||
            !int.TryParse(parts[2], out int min) ||
            !int.TryParse(parts[3], out int max))
            return;

        var prop = typeof(SettingsViewModel).GetProperty(parts[1]);
        if (prop?.GetValue(vm) is int current)
        {
            prop.SetValue(vm, Math.Clamp(current + delta, min, max));
        }
    }
}
