using System.Threading.Tasks;
using System.Windows;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.Views;

namespace NexusTerm.Presentation.Services;

public sealed class WpfHostKeyUiService : IHostKeyUiService
{
    public bool ConfirmNewKey(string host, int port, string algorithm, string fingerprint)
        => InvokeOnUiThread(() =>
        {
            var prompt = LocalizationManager.Format("HostKey_NewPrompt", host, port, algorithm, fingerprint);
            if (string.IsNullOrEmpty(prompt))
            {
                prompt = $"The server '{host}:{port}' is unknown. Do you trust this host?\n\n" +
                         $"Algorithm: {algorithm}\n" +
                         $"Fingerprint: {fingerprint}\n\n" +
                         "If you accept, this connection will be established and the key will be saved for future connections.";
            }

            var title = LocalizationManager.GetString("HostKey_NewTitle", "SSH Host Key Verification");

            var result = CustomMessageBox.Show(
                prompt,
                title,
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Question);

            return result == System.Windows.MessageBoxResult.Yes;
        });

    public bool ConfirmChangedKey(string host, int port, string algorithm, string oldFingerprint, string newFingerprint)
        => InvokeOnUiThread(() =>
        {
            var prompt = LocalizationManager.Format("HostKey_ChangedPrompt", host, port, oldFingerprint, newFingerprint);
            if (string.IsNullOrEmpty(prompt))
            {
                prompt = $"WARNING: POTENTIAL SECURITY BREACH!\n\n" +
                         $"The host key for '{host}:{port}' has changed!\n\n" +
                         $"Old Fingerprint: {oldFingerprint}\n" +
                         $"New Fingerprint: {newFingerprint}\n\n" +
                         "Someone might be intercepting your connection (Man-in-the-Middle). " +
                         "Only accept if you know the administrator has updated the server key.";
            }

            var title = LocalizationManager.GetString("HostKey_ChangedTitle", "SSH HOST KEY MISMATCH");

            var result = CustomMessageBox.Show(
                prompt,
                title,
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning);

            return result == System.Windows.MessageBoxResult.Yes;
        });

    public Task<bool> ConfirmNewKeyAsync(string host, int port, string algorithm, string fingerprint)
        => Task.FromResult(ConfirmNewKey(host, port, algorithm, fingerprint));

    public Task<bool> ConfirmChangedKeyAsync(string host, int port, string algorithm, string oldFingerprint, string newFingerprint)
        => Task.FromResult(ConfirmChangedKey(host, port, algorithm, oldFingerprint, newFingerprint));

    // Blocking Invoke from a background thread is intentional here: SSH.NET's
    // HostKeyReceived handler must answer synchronously. The UI thread itself
    // stays free to pump messages and show the dialog.
    private static T InvokeOnUiThread<T>(Func<T> func)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher
            ?? throw new InvalidOperationException("WPF application dispatcher is not available.");
        return dispatcher.Invoke(func);
    }
}
