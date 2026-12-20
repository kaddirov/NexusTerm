using System;
using System.Windows;
using System.Windows.Input;

namespace NexusTerm.Presentation.Views;

public partial class CustomMessageBoxWindow : Window
{
    public MessageBoxResult Result { get; private set; } = MessageBoxResult.None;

    public CustomMessageBoxWindow(string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
    {
        InitializeComponent();
        Topmost = true;
        
        TitleText.Text = string.IsNullOrEmpty(caption) ? "Notification" : caption;
        MessageText.Text = messageBoxText;

        SetupIcon(icon);
        SetupButtons(button);
    }

    private void SetupIcon(MessageBoxImage icon)
    {
        string iconEmoji = "ℹ️";
        switch (icon)
        {
            case MessageBoxImage.Error: // Also Hand, Stop
                iconEmoji = "❌";
                break;
            case MessageBoxImage.Warning: // Also Exclamation
                iconEmoji = "⚠️";
                break;
            case MessageBoxImage.Question:
                iconEmoji = "❓";
                break;
            case MessageBoxImage.Information: // Also Asterisk
                iconEmoji = "ℹ️";
                break;
        }

        TitleIconText.Text = iconEmoji;
        MessageIconText.Text = iconEmoji;
    }

    private void SetupButtons(MessageBoxButton button)
    {
        // Reset all visibility
        BtnOk.Visibility = Visibility.Collapsed;
        BtnCancel.Visibility = Visibility.Collapsed;
        BtnYes.Visibility = Visibility.Collapsed;
        BtnNo.Visibility = Visibility.Collapsed;

        switch (button)
        {
            case MessageBoxButton.OK:
                BtnOk.Visibility = Visibility.Visible;
                BtnOk.IsDefault = true;
                break;
            case MessageBoxButton.OKCancel:
                BtnOk.Visibility = Visibility.Visible;
                BtnCancel.Visibility = Visibility.Visible;
                BtnOk.IsDefault = true;
                break;
            case MessageBoxButton.YesNo:
                BtnYes.Visibility = Visibility.Visible;
                BtnNo.Visibility = Visibility.Visible;
                BtnYes.IsDefault = true;
                BtnNo.IsCancel = true; // Escape key falls back to Non/Cancel
                break;
            case MessageBoxButton.YesNoCancel:
                BtnYes.Visibility = Visibility.Visible;
                BtnNo.Visibility = Visibility.Visible;
                BtnCancel.Visibility = Visibility.Visible;
                BtnYes.IsDefault = true;
                break;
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
        Result = MessageBoxResult.Cancel;
        DialogResult = false;
        Close();
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.OK;
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.Cancel;
        DialogResult = false;
        Close();
    }

    private void BtnYes_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.Yes;
        DialogResult = true;
        Close();
    }

    private void BtnNo_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.No;
        DialogResult = false;
        Close();
    }
}
