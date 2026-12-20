using System.Collections.ObjectModel;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Presentation.Services;

public sealed class ToastService : IToastService
{
    public ObservableCollection<ToastMessage> ActiveToasts { get; } = new();

    public void Show(string message, string title = "", ToastType type = ToastType.Information)
    {
        var toast = new ToastMessage
        {
            Message = message,
            Title = title,
            Type = type
        };

        // Ensure we operate on the UI thread
        if (System.Windows.Application.Current?.Dispatcher != null)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                ActiveToasts.Add(toast);
                
                // Auto-remove after 5 seconds
                Task.Delay(5000).ContinueWith(_ => 
                {
                    System.Windows.Application.Current.Dispatcher.Invoke(() => Remove(toast));
                });
            });
        }
    }

    public void Success(string message, string title = "Succès") => Show(message, title, ToastType.Success);
    public void Error(string message, string title = "Erreur") => Show(message, title, ToastType.Error);
    public void Warning(string message, string title = "Attention") => Show(message, title, ToastType.Warning);
    public void Information(string message, string title = "Info") => Show(message, title, ToastType.Information);

    public void Remove(ToastMessage toast)
    {
        ActiveToasts.Remove(toast);
    }
}
