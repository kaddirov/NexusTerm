using System;
using System.Windows;
using System.Windows.Input;

namespace NexusTerm.Presentation.Views;

public partial class PromptWindow : Window
{
    public PromptWindow(string title, string message, string defaultResponse = "")
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        InputTextBox.Text = defaultResponse;
        InputTextBox.SelectAll();
        InputTextBox.Focus();
    }

    public string ResponseText => InputTextBox.Text;

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, MouseButtonEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void btnOk_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void btnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
