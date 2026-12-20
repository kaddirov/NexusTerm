using System.Windows;
using System.Windows.Controls;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.Services;

namespace NexusTerm.Presentation.Controls;

public partial class ToastNotification : System.Windows.Controls.UserControl
{
    public ToastNotification()
    {
        InitializeComponent();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ToastMessage toast)
        {
            var app = (App)System.Windows.Application.Current;
            var toastService = (IToastService)app.ServiceProvider.GetService(typeof(IToastService))!;
            toastService.Remove(toast);
        }
    }
}
