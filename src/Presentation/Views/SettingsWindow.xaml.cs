using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using NexusTerm.Domain.Models;
using NexusTerm.Presentation.ViewModels;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.Views;

public partial class SettingsWindow : Window
{
    private const string HighlightSampleLine = "[OK] eth0 UP 192.168.1.10 | WARN: latency TIMEOUT | ERROR: eth1 DOWN";
    private readonly IEventAggregator _eventAggregator;
    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(SettingsViewModel viewModel, IEventAggregator eventAggregator)
    {
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));
        _viewModel = viewModel;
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

        AttachHighlightPreviewHandlers();
        UpdateHighlightPreview();

        Closed += (_, _) =>
        {
            DetachHighlightPreviewHandlers();
            _eventAggregator.Unsubscribe(this);
        };
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnManageIconsClick(object sender, RoutedEventArgs e)
    {
        _eventAggregator.Publish(new ShowIconManagerMessage());
    }

    private void OnOpenAuditLogClick(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is not App app)
        {
            return;
        }

        var auditLogger = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
            .GetRequiredService<NexusTerm.Application.Interfaces.ISecureAuditLogger>(app.ServiceProvider);
        var auditVm = new AuditLogViewModel(auditLogger);
        var dialog = new AuditLogWindow(auditVm)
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
        {
            return;
        }

        var parts = tag.Split('|');
        if (parts.Length != 4 || DataContext is not SettingsViewModel vm)
        {
            return;
        }

        if (!int.TryParse(parts[0], out int delta) ||
            !int.TryParse(parts[2], out int min) ||
            !int.TryParse(parts[3], out int max))
        {
            return;
        }

        var prop = typeof(SettingsViewModel).GetProperty(parts[1]);
        if (prop?.GetValue(vm) is int current)
        {
            prop.SetValue(vm, Math.Clamp(current + delta, min, max));
        }
    }

    private void ShortcutPill_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not KeyboardShortcutItem item ||
            DataContext is not SettingsViewModel vm)
        {
            return;
        }

        var others = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var shortcut in vm.KeyboardShortcuts)
        {
            if (ReferenceEquals(shortcut, item) || string.IsNullOrWhiteSpace(shortcut.Gesture))
            {
                continue;
            }

            others.TryAdd(shortcut.Gesture, shortcut.DisplayName);
        }

        var modal = new ShortcutCaptureWindow(item.DisplayName, item.Gesture, others)
        {
            Owner = this
        };

        if (modal.ShowDialog() == true && !string.IsNullOrWhiteSpace(modal.CapturedGesture))
        {
            item.Gesture = modal.CapturedGesture;
        }
    }

    private void HighlightColorPicker_ColorChanged(object? sender, string? colorHex)
    {
        _ = sender;
        _ = colorHex;
        _viewModel.NotifyHighlightPreviewChanged();
    }

    private void AttachHighlightPreviewHandlers()
    {
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.HighlightRules.CollectionChanged += OnHighlightRulesCollectionChanged;
    }

    private void DetachHighlightPreviewHandlers()
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.HighlightRules.CollectionChanged -= OnHighlightRulesCollectionChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsViewModel.EnableKeywordHighlighting)
            or nameof(SettingsViewModel.SshForegroundColor)
            or nameof(SettingsViewModel.HighlightPreviewVersion))
        {
            UpdateHighlightPreview();
        }
    }

    private void OnHighlightRulesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateHighlightPreview();
    }

    private void UpdateHighlightPreview()
    {
        if (LiveHighlightPreviewText is null)
        {
            return;
        }

        LiveHighlightPreviewText.Inlines.Clear();
        var defaultBrush = ParseBrush(_viewModel.SshForegroundColor, System.Windows.Media.Brushes.LightGray);

        if (!_viewModel.EnableKeywordHighlighting)
        {
            LiveHighlightPreviewText.Inlines.Add(new Run(HighlightSampleLine) { Foreground = defaultBrush });
            return;
        }

        // First-match-wins per character position
        var colors = new System.Windows.Media.Brush?[HighlightSampleLine.Length];
        foreach (var rule in _viewModel.HighlightRules)
        {
            if (!rule.IsEnabled || string.IsNullOrWhiteSpace(rule.Pattern))
            {
                continue;
            }

            var brush = ParseBrush(rule.ColorHex, defaultBrush);
            var options = rule.IgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None;
            try
            {
                foreach (Match match in Regex.Matches(HighlightSampleLine, rule.Pattern, options, TimeSpan.FromMilliseconds(50)))
                {
                    if (!match.Success || match.Length == 0)
                    {
                        continue;
                    }

                    for (int i = match.Index; i < match.Index + match.Length && i < colors.Length; i++)
                    {
                        colors[i] ??= brush;
                    }
                }
            }
            catch (RegexMatchTimeoutException) { }
            catch (ArgumentException) { }
        }

        int start = 0;
        while (start < HighlightSampleLine.Length)
        {
            var currentBrush = colors[start];
            int end = start + 1;
            while (end < HighlightSampleLine.Length && ReferenceEquals(colors[end], currentBrush))
            {
                end++;
            }

            LiveHighlightPreviewText.Inlines.Add(new Run(HighlightSampleLine[start..end])
            {
                Foreground = currentBrush ?? defaultBrush
            });
            start = end;
        }
    }

    private static System.Windows.Media.Brush ParseBrush(string? hex, System.Windows.Media.Brush fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        catch
        {
            return fallback;
        }
    }
}
