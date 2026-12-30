using System;
using System.Windows;

namespace NexusTerm.Presentation.Views;

public static class CustomMessageBox
{
    public static MessageBoxResult Show(string messageBoxText, string caption = "Notification",
        MessageBoxButton button = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.None)
    {
        Window? owner = GetActiveWindow();
        if (owner != null)
        {
            return Show(owner, messageBoxText, caption, button, icon);
        }

        // Fallback if no active window
        var dialog = new CustomMessageBoxWindow(messageBoxText, caption, button, icon)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        dialog.ShowDialog();
        return dialog.Result;
    }

    public static MessageBoxResult Show(Window? owner, string messageBoxText, string caption = "Notification",
        MessageBoxButton button = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.None)
    {
        bool canSetOwner = owner != null && owner.IsLoaded && owner.IsVisible;

        var dialog = new CustomMessageBoxWindow(messageBoxText, caption, button, icon);
        if (canSetOwner)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
        return dialog.Result;
    }

    private static Window? GetActiveWindow()
    {
        if (System.Windows.Application.Current == null)
        {
            return null;
        }

        foreach (Window window in System.Windows.Application.Current.Windows)
        {
            if (window.IsActive && window.IsLoaded && window.IsVisible)
            {
                return window;
            }
        }

        var main = System.Windows.Application.Current.MainWindow;
        if (main != null && main.IsLoaded && main.IsVisible)
        {
            return main;
        }

        return null;
    }
}
