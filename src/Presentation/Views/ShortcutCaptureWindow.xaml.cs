using System.Windows;
using System.Windows.Input;
using NexusTerm.Presentation.Services;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Views;

/// <summary>
/// Modal dialog for capturing a new keyboard shortcut gesture.
/// </summary>
public partial class ShortcutCaptureWindow : Window
{
    private readonly Dictionary<string, string> _otherShortcutsByGesture;

    public string? CapturedGesture { get; private set; }

    public ShortcutCaptureWindow(
        string actionLabel,
        string currentGesture,
        IReadOnlyDictionary<string, string> otherShortcutsByLabel)
    {
        InitializeComponent();

        TitleText.Text = actionLabel;
        _otherShortcutsByGesture = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (otherShortcutsByLabel != null)
        {
            foreach (var entry in otherShortcutsByLabel)
            {
                if (!string.IsNullOrWhiteSpace(entry.Key))
                {
                    _otherShortcutsByGesture[entry.Key.Trim()] = entry.Value;
                }
            }
        }

        UpdatePreview(currentGesture);
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var actualKey = e.Key == Key.System ? e.SystemKey : e.Key;

        if (actualKey == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
            return;
        }

        if (IsModifierOnlyKey(actualKey))
        {
            e.Handled = true;
            return;
        }

        var formatted = ShortcutHelper.Format(Keyboard.Modifiers, actualKey);
        UpdatePreview(formatted);
        e.Handled = true;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void UpdatePreview(string? gesture)
    {
        CapturedGesture = gesture;
        KeycapsItemsControl.ItemsSource = KeyboardShortcutItem.FormatKeyParts(gesture);

        if (!string.IsNullOrWhiteSpace(gesture) &&
            _otherShortcutsByGesture.TryGetValue(gesture.Trim(), out var conflictLabel))
        {
            ConflictText.Text = $"Conflit avec « {conflictLabel} »";
            ConflictNotice.Visibility = Visibility.Visible;
        }
        else
        {
            ConflictText.Text = string.Empty;
            ConflictNotice.Visibility = Visibility.Collapsed;
        }
    }

    private static bool IsModifierOnlyKey(Key key)
    {
        return key is Key.LeftCtrl
            or Key.RightCtrl
            or Key.LeftShift
            or Key.RightShift
            or Key.LeftAlt
            or Key.RightAlt
            or Key.LWin
            or Key.RWin
            or Key.System;
    }
}
