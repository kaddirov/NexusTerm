using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NexusTerm.Application.DTOs;

namespace NexusTerm.Presentation.Views;

public partial class SftpPropertiesWindow : Window
{
    private readonly FileDetailsDto _details;
    private readonly Func<string, string, bool, string?, string?, string?, Task>? _onApply;
    private readonly Func<string, bool, Task<string>>? _onPreview;
    private bool _syncing;

    public SftpPropertiesWindow(
        FileDetailsDto details,
        Func<string, string, bool, string?, string?, string?, Task>? onApply = null,
        Func<string, bool, Task<string>>? onPreview = null)
    {
        InitializeComponent();
        _details = details;
        _onApply = onApply;
        _onPreview = onPreview;

        Title = $"Propriétés - {details.Name}";
        TitleText.Text = details.IsDirectory ? "Propriétés du dossier" : "Propriétés du fichier";

        TxtName.Text = details.Name;
        TxtType.Text = details.IsDirectory ? "Dossier" : "Fichier";
        TxtPath.Text = details.FullPath;
        TxtSize.Text = FormatSize(details.Length, details.IsDirectory);
        TxtPermissions.Text = details.Permissions;
        TxtOwnerGroup.Text = $"UID: {details.Owner} / GID: {details.Group}";
        TxtModified.Text = details.LastWriteTime.ToString("dd/MM/yyyy HH:mm:ss");

        var match = Regex.Match(details.Permissions, @"\((\d{3,4})\)");
        string initialOctal = match.Success ? match.Groups[1].Value : "644";
        SetOctalAndCheckBoxes(initialOctal);

        bool canEdit = _onApply != null;
        PermissionsEditorPanel.Visibility = canEdit ? Visibility.Visible : Visibility.Collapsed;
        BtnApply.Visibility = canEdit ? Visibility.Visible : Visibility.Collapsed;
        RecursivePanel.Visibility = details.IsDirectory ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetOctalAndCheckBoxes(string octal)
    {
        _syncing = true;
        try
        {
            TxtOctal.Text = octal;
            string three = octal.Length == 4 ? octal.Substring(1) : octal;
            if (three.Length == 3 &&
                int.TryParse(three[0].ToString(), out int u) &&
                int.TryParse(three[1].ToString(), out int g) &&
                int.TryParse(three[2].ToString(), out int o))
            {
                ChkOwnerR.IsChecked = (u & 4) != 0;
                ChkOwnerW.IsChecked = (u & 2) != 0;
                ChkOwnerX.IsChecked = (u & 1) != 0;

                ChkGroupR.IsChecked = (g & 4) != 0;
                ChkGroupW.IsChecked = (g & 2) != 0;
                ChkGroupX.IsChecked = (g & 1) != 0;

                ChkOtherR.IsChecked = (o & 4) != 0;
                ChkOtherW.IsChecked = (o & 2) != 0;
                ChkOtherX.IsChecked = (o & 1) != 0;
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void PermCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;
        try
        {
            int u = (ChkOwnerR.IsChecked == true ? 4 : 0) + (ChkOwnerW.IsChecked == true ? 2 : 0) + (ChkOwnerX.IsChecked == true ? 1 : 0);
            int g = (ChkGroupR.IsChecked == true ? 4 : 0) + (ChkGroupW.IsChecked == true ? 2 : 0) + (ChkGroupX.IsChecked == true ? 1 : 0);
            int o = (ChkOtherR.IsChecked == true ? 4 : 0) + (ChkOtherW.IsChecked == true ? 2 : 0) + (ChkOtherX.IsChecked == true ? 1 : 0);
            TxtOctal.Text = $"{u}{g}{o}";
        }
        finally
        {
            _syncing = false;
        }
    }

    private void TxtOctal_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncing || !Regex.IsMatch(TxtOctal.Text, "^[0-7]{3,4}$"))
        {
            return;
        }

        SetOctalAndCheckBoxes(TxtOctal.Text);
    }

    private async void BtnPreview_Click(object sender, RoutedEventArgs e)
    {
        if (_onPreview == null)
        {
            return;
        }

        try
        {
            BtnPreview.IsEnabled = false;
            TxtPreview.Visibility = Visibility.Visible;
            TxtPreview.Text = "Analyse en cours...";
            bool recursive = _details.IsDirectory && ChkRecursive.IsChecked == true;
            TxtPreview.Text = await _onPreview(_details.FullPath, recursive);
        }
        catch (Exception ex)
        {
            TxtPreview.Text = $"Erreur d'aperçu : {ex.Message}";
        }
        finally
        {
            BtnPreview.IsEnabled = true;
        }
    }

    private async void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        if (_onApply == null)
        {
            return;
        }

        string octal = TxtOctal.Text.Trim();
        if (!Regex.IsMatch(octal, "^[0-7]{3,4}$"))
        {
            ShowStatus("Mode octal invalide (ex : 755 ou 0644).", isError: true);
            return;
        }

        try
        {
            BtnApply.IsEnabled = false;
            bool recursive = _details.IsDirectory && ChkRecursive.IsChecked == true;
            string? owner = string.IsNullOrWhiteSpace(TxtNewOwner.Text) ? null : TxtNewOwner.Text.Trim();
            string? group = string.IsNullOrWhiteSpace(TxtNewGroup.Text) ? null : TxtNewGroup.Text.Trim();
            string? sudoPassword = string.IsNullOrEmpty(PwdSudo.Password) ? null : PwdSudo.Password;

            await _onApply(_details.FullPath, octal, recursive, owner, group, sudoPassword);
            ShowStatus("Permissions appliquées avec succès.", isError: false);
        }
        catch (Exception ex)
        {
            ShowStatus($"Erreur : {ex.Message}", isError: true);
        }
        finally
        {
            BtnApply.IsEnabled = true;
        }
    }

    private void ShowStatus(string message, bool isError)
    {
        TxtStatus.Text = message;
        TxtStatus.Foreground = isError
            ? (System.Windows.Media.Brush)FindResource("DangerBrush")
            : (System.Windows.Media.Brush)FindResource("SuccessBrush");
        TxtStatus.Visibility = Visibility.Visible;
    }

    private string FormatSize(long bytes, bool isDirectory)
    {
        if (isDirectory)
        {
            return $"{bytes} octets";
        }

        string[] suffixes = { "B", "KB", "MB", "GB", "TB", "PB" };
        int counter = 0;
        decimal number = bytes;
        while (Math.Round(number / 1024) >= 1)
        {
            number /= 1024;
            counter++;
        }
        return $"{number:n1} {suffixes[counter]} ({bytes:n0} octets)";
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

    private void btnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
