// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: WpfDialogService.cs
// Layer: Presentation
// Responsibility: WPF implementation of IDialogService using PromptWindow and MessageBox
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System.Threading.Tasks;
using System.Windows;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.Views;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Implements <see cref="IDialogService"/> using standard WPF windows and dialogs.
/// </summary>
public sealed class WpfDialogService : IDialogService
{
    /// <inheritdoc/>
    public Task<string?> ShowPromptAsync(string title, string message, string defaultResponse = "")
    {
        return System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var prompt = new PromptWindow(title, message, defaultResponse)
            {
                Owner = System.Windows.Application.Current.MainWindow
            };

            if (prompt.ShowDialog() == true)
            {
                return Task.FromResult<string?>(prompt.ResponseText);
            }

            return Task.FromResult<string?>(null);
        });
    }

    /// <inheritdoc/>
    public Task<bool> ShowConfirmationAsync(string title, string message)
    {
        return System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var result = CustomMessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
            return Task.FromResult(result == MessageBoxResult.Yes);
        });
    }

    /// <inheritdoc/>
    public Task ShowMessageAsync(string title, string message, bool isError = false)
    {
        return System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var image = isError ? MessageBoxImage.Error : MessageBoxImage.Information;
            CustomMessageBox.Show(message, title, MessageBoxButton.OK, image);
            return Task.CompletedTask;
        });
    }

    /// <inheritdoc/>
    public Task<string?> ShowOpenFileDialogAsync(string filter = "All files (*.*)|*.*", string? title = null)
    {
        return System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = filter
            };
            if (!string.IsNullOrEmpty(title))
            {
                dialog.Title = title;
            }

            var owner = System.Windows.Application.Current.MainWindow;
            bool? result = owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();

            return Task.FromResult(result == true ? dialog.FileName : null);
        });
    }

    /// <inheritdoc/>
    public Task<string[]> ShowOpenMultipleFilesDialogAsync(string filter = "All files (*.*)|*.*", string? title = null)
    {
        return System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = filter,
                Multiselect = true
            };
            if (!string.IsNullOrEmpty(title))
            {
                dialog.Title = title;
            }

            var owner = System.Windows.Application.Current.MainWindow;
            bool? result = owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();

            return Task.FromResult(result == true ? dialog.FileNames : Array.Empty<string>());
        });
    }

    /// <inheritdoc/>
    public Task<string?> ShowSaveFileDialogAsync(string? defaultFileName = null, string filter = "All files (*.*)|*.*", string? defaultExt = null, string? title = null)
    {
        return System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = filter
            };
            if (!string.IsNullOrEmpty(defaultFileName))
            {
                dialog.FileName = defaultFileName;
            }
            if (!string.IsNullOrEmpty(defaultExt))
            {
                dialog.DefaultExt = defaultExt;
            }
            if (!string.IsNullOrEmpty(title))
            {
                dialog.Title = title;
            }

            var owner = System.Windows.Application.Current.MainWindow;
            bool? result = owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();

            return Task.FromResult(result == true ? dialog.FileName : null);
        });
    }

    /// <inheritdoc/>
    public Task<(string Name, string IconKey)?> ShowNewFolderDialogAsync(string defaultName = "Nouveau dossier")
    {
        return System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var dialog = new NewFolderWindow(defaultName)
            {
                Owner = System.Windows.Application.Current.MainWindow
            };

            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.ResponseText))
            {
                return Task.FromResult<(string Name, string IconKey)?>((dialog.ResponseText.Trim(), dialog.SelectedIconKey));
            }

            return Task.FromResult<(string Name, string IconKey)?>(null);
        });
    }

    /// <inheritdoc/>
    public Task<string?> ShowIconPickerDialogAsync()
    {
        return System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var app = System.Windows.Application.Current as App;
            if (app?.ServiceProvider == null)
            {
                return Task.FromResult<string?>(null);
            }

            var vmFactory = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<Func<ViewModels.IconPickerViewModel>>(app.ServiceProvider);
            if (vmFactory == null)
            {
                return Task.FromResult<string?>(null);
            }

            var pickerVm = vmFactory();
            var dialog = new IconPickerView(pickerVm)
            {
                Owner = System.Windows.Application.Current.MainWindow
            };

            if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(pickerVm.SelectedIconKey))
            {
                return Task.FromResult<string?>(pickerVm.SelectedIconKey);
            }

            return Task.FromResult<string?>(null);
        });
    }
}
