using System;
using System.Windows;
using System.Windows.Input;

namespace NexusTerm.Presentation.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = $"v{Services.UpdateService.CurrentVersionText}";
        if (Services.UpdateService.LatestUpdate is { } update)
        {
            _pendingUpdate = update;
            UpdateStatusText.Text = $"Nouvelle version {Services.UpdateService.FormatVersion(update.LatestVersion)} disponible.";
            UpdateStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
            CheckUpdateButton.Visibility = Visibility.Collapsed;
            InstallUpdateButton.Visibility = Visibility.Visible;
        }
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
        Close();
    }

    private void btnOk_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private Services.UpdateInfo? _pendingUpdate;

    private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        CheckUpdateButton.Content = "Vérification...";
        InstallUpdateButton.Visibility = Visibility.Collapsed;
        UpdateProgressBar.IsIndeterminate = true;
        UpdateProgressBar.Visibility = Visibility.Visible;
        UpdateProgressLabel.Visibility = Visibility.Collapsed;
        UpdateStatusText.Foreground = (System.Windows.Media.Brush)FindResource("PrimaryTextBrush");
        UpdateStatusText.Text = "Recherche d'une mise à jour…";

        try
        {
            var update = await Services.UpdateService.CheckForUpdateAsync();
            UpdateProgressBar.IsIndeterminate = false;
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            if (update is null)
            {
                _pendingUpdate = null;
                UpdateStatusText.Foreground = (System.Windows.Media.Brush)FindResource("SuccessBrush");
                UpdateStatusText.Text = $"✓ À jour ({Services.UpdateService.FormatVersion(Services.UpdateService.CurrentVersion)}).";
                return;
            }

            _pendingUpdate = update;
            UpdateStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
            UpdateStatusText.Text = $"Nouvelle version {Services.UpdateService.FormatVersion(update.LatestVersion)} disponible.";
            CheckUpdateButton.Visibility = Visibility.Collapsed;
            InstallUpdateButton.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            _pendingUpdate = null;
            UpdateProgressBar.IsIndeterminate = false;
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            UpdateStatusText.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
            UpdateStatusText.Text = $"Erreur : {ex.Message}";
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
            CheckUpdateButton.Content = "Vérifier les mises à jour";
        }
    }

    private async void InstallUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null)
        {
            return;
        }

        InstallUpdateButton.IsEnabled = false;
        CheckUpdateButton.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = $"Téléchargement de la version {Services.UpdateService.FormatVersion(_pendingUpdate.LatestVersion)}...";
        UpdateProgressBar.Value = 0;
        UpdateProgressBar.Visibility = Visibility.Visible;
        UpdateProgressLabel.Visibility = Visibility.Visible;

        var progress = new Progress<(long BytesRead, long? TotalBytes)>(p =>
        {
            var (percent, isIndeterminate, label) = Services.UpdateService.FormatProgress(p.BytesRead, p.TotalBytes);
            UpdateProgressBar.IsIndeterminate = isIndeterminate;
            UpdateProgressBar.Value = percent;
            UpdateProgressLabel.Text = label;
        });

        try
        {
            await Services.UpdateService.DownloadAndInstallAsync(_pendingUpdate.DownloadUrl, progress);
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = $"Échec du téléchargement : {ex.Message}";
            UpdateProgressBar.Value = 0;
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            UpdateProgressLabel.Visibility = Visibility.Collapsed;
            InstallUpdateButton.IsEnabled = true;
            CheckUpdateButton.Visibility = Visibility.Visible;
            CheckUpdateButton.IsEnabled = true;
        }
    }
}
