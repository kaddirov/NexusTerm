using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using NexusTerm.Presentation.Core;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

/// <summary>
/// Code-behind for AddCredentialDialog. Handles PasswordBox binding and window chrome.
/// </summary>
public partial class AddCredentialDialog : Window
{
    public AddCredentialDialog()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is AddCredentialViewModel vm)
        {
            vm.CloseRequested += (result) =>
            {
                DialogResult = result;
                Close();
            };



            vm.BrowsePrivateKeyRequested += (callback) =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Sélectionner une clé privée SSH",
                    Filter = "Fichiers de clé SSH (*.pem;*.ppk;*.key;id_rsa;id_ed25519)|*.pem;*.ppk;*.key;id_rsa;id_ed25519|Tous les fichiers (*.*)|*.*"
                };

                if (dialog.ShowDialog(this) == true)
                {
                    callback(dialog.FileName);
                }
                else
                {
                    callback(null);
                }
            };

            void UpdatePasswordBox()
            {
                if (vm.Password != null && vm.Password.Length > 0)
                {
                    var valuePtr = System.Runtime.InteropServices.Marshal.SecureStringToBSTR(vm.Password);
                    try
                    {
                        var plainPassword = System.Runtime.InteropServices.Marshal.PtrToStringBSTR(valuePtr);
                        if (PasswordInput.Password != plainPassword)
                        {
                            PasswordInput.Password = plainPassword;
                        }
                    }
                    finally
                    {
                        System.Runtime.InteropServices.Marshal.ZeroFreeBSTR(valuePtr);
                    }
                }
            }

            // Populate immediately if it's already in the ViewModel (e.g. from Edit)
            UpdatePasswordBox();

            vm.PropertyChanged += (s, args) =>
            {
                if (args.PropertyName == nameof(vm.Password))
                {
                    UpdatePasswordBox();
                }
            };
        }
    }

    /// <summary>
    /// Bridges the PasswordBox.SecurePassword to the ViewModel (PasswordBox doesn't support binding).
    /// </summary>
    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (PasswordInput.Visibility == Visibility.Visible && DataContext is AddCredentialViewModel vm && sender is PasswordBox pb)
        {
            vm.Password = pb.SecurePassword;
        }
    }

    private void VisiblePasswordInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (VisiblePasswordInput.Visibility == Visibility.Visible && DataContext is AddCredentialViewModel vm)
        {
            var securePassword = new System.Security.SecureString();
            foreach (char c in VisiblePasswordInput.Text)
            {
                securePassword.AppendChar(c);
            }
            vm.Password = securePassword;
        }
    }

    private void RevealButton_Checked(object sender, RoutedEventArgs e)
    {
        PasswordInput.Visibility = Visibility.Collapsed;
        VisiblePasswordInput.Visibility = Visibility.Visible;
        VisiblePasswordInput.Text = PasswordInput.Password;
        VisiblePasswordInput.Focus();
        VisiblePasswordInput.CaretIndex = VisiblePasswordInput.Text.Length;
    }

    private void RevealButton_Unchecked(object sender, RoutedEventArgs e)
    {
        VisiblePasswordInput.Visibility = Visibility.Collapsed;
        PasswordInput.Visibility = Visibility.Visible;
        PasswordInput.Password = VisiblePasswordInput.Text;
        VisiblePasswordInput.Text = string.Empty; // Zero out visible plaintext immediately
        PasswordInput.Focus();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, MouseButtonEventArgs e)
    {
        VisiblePasswordInput.Text = string.Empty;
        PasswordInput.Password = string.Empty;
        DialogResult = false;
        Close();
    }
}
