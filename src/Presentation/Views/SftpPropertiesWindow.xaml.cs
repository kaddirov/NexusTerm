using System;
using System.Windows;
using System.Windows.Input;
using NexusTerm.Application.DTOs;

namespace NexusTerm.Presentation.Views;

public partial class SftpPropertiesWindow : Window
{
    public SftpPropertiesWindow(FileDetailsDto details)
    {
        InitializeComponent();
        
        Title = $"Propriétés - {details.Name}";
        TitleText.Text = details.IsDirectory ? "Propriétés du dossier" : "Propriétés du fichier";
        
        TxtName.Text = details.Name;
        TxtType.Text = details.IsDirectory ? "Dossier" : "Fichier";
        TxtPath.Text = details.FullPath;
        TxtSize.Text = FormatSize(details.Length, details.IsDirectory);
        TxtPermissions.Text = details.Permissions;
        TxtOwnerGroup.Text = $"UID: {details.Owner} / GID: {details.Group}";
        TxtModified.Text = details.LastWriteTime.ToString("dd/MM/yyyy HH:mm:ss");
    }

    private string FormatSize(long bytes, bool isDirectory)
    {
        if (isDirectory)
        {
            return $"{bytes} octets"; // Note: folder size is typically size of its entry (e.g. 4096 bytes)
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
