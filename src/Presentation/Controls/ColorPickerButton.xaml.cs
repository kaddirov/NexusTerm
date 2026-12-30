using System;
using System.Collections.Generic;
using System.Windows;

namespace NexusTerm.Presentation.Controls;

public partial class ColorPickerButton : System.Windows.Controls.UserControl
{
    public static readonly IReadOnlyList<string> DefaultPresets = new[]
    {
        "#f87171", "#fb923c", "#fbbf24", "#4ade80", "#22d3ee", "#60a5fa", "#a78bfa", "#f472b6",
        "#ef4444", "#f97316", "#eab308", "#10b981", "#06b6d4", "#3b82f6", "#8b5cf6", "#94a3b8"
    };

    public static readonly DependencyProperty ColorHexProperty =
        DependencyProperty.Register(
            nameof(ColorHex),
            typeof(string),
            typeof(ColorPickerButton),
            new FrameworkPropertyMetadata(
                string.Empty,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnColorHexChanged));

    public static readonly DependencyProperty PresetsProperty =
        DependencyProperty.Register(
            nameof(Presets),
            typeof(IEnumerable<string>),
            typeof(ColorPickerButton),
            new PropertyMetadata(DefaultPresets));

    public event EventHandler<string?>? ColorChanged;

    public ColorPickerButton()
    {
        InitializeComponent();
    }

    public string ColorHex
    {
        get => (string)GetValue(ColorHexProperty);
        set => SetValue(ColorHexProperty, value);
    }

    public IEnumerable<string> Presets
    {
        get => (IEnumerable<string>)GetValue(PresetsProperty);
        set => SetValue(PresetsProperty, value);
    }

    private static void OnColorHexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorPickerButton picker)
        {
            picker.ColorChanged?.Invoke(picker, e.NewValue as string);
        }
    }

    private void PaletteSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string hex)
        {
            ColorHex = hex;
            SwatchToggle.IsChecked = false;
        }
    }

    private void MoreColors_Click(object sender, RoutedEventArgs e)
    {
        SwatchToggle.IsChecked = false;

        using var dialog = new System.Windows.Forms.ColorDialog
        {
            AllowFullOpen = true,
            FullOpen = true,
            AnyColor = true
        };

        try
        {
            if (!string.IsNullOrWhiteSpace(ColorHex))
            {
                dialog.Color = System.Drawing.ColorTranslator.FromHtml(ColorHex);
            }
        }
        catch (Exception)
        {
            // Keep default dialog color if current hex is invalid or incomplete.
        }

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            ColorHex = $"#{dialog.Color.R:x2}{dialog.Color.G:x2}{dialog.Color.B:x2}";
        }
    }
}
