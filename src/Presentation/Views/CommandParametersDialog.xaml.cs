using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusTerm.Domain.Models;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace NexusTerm.Presentation.Views;

public partial class CommandParametersDialog : Window
{
    private readonly CommandSnippet _snippet;
    private readonly List<CommandParameter> _parameters;
    private readonly Dictionary<string, WpfTextBox> _inputControls = new();

    public string? FinalCommand { get; private set; }

    public CommandParametersDialog(CommandSnippet snippet)
    {
        _snippet = snippet ?? throw new ArgumentNullException(nameof(snippet));
        _parameters = snippet.ExtractParameters();

        InitializeComponent();

        CommandSnippetTitle.Text = snippet.Title;
        CommandSnippetCategory.Text = $"{snippet.Category} — Template: {snippet.CommandText}";

        BuildParameterFields();
        UpdatePreview();
    }

    private void BuildParameterFields()
    {
        ParametersPanel.Children.Clear();
        _inputControls.Clear();

        bool isFirst = true;

        foreach (var param in _parameters)
        {
            var paramContainer = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 10)
            };

            var label = new TextBlock
            {
                Text = param.Name.ToUpperInvariant().Replace('_', ' '),
                Style = TryFindResource("FormLabelStyle") as Style,
                Margin = new Thickness(0, 0, 0, 4)
            };

            var textBox = new WpfTextBox
            {
                Text = param.DefaultValue,
                Style = TryFindResource("DarkTextBoxStyle") as Style,
                Height = 32,
                Tag = param
            };

            textBox.TextChanged += (s, e) => UpdatePreview();

            paramContainer.Children.Add(label);
            paramContainer.Children.Add(textBox);
            ParametersPanel.Children.Add(paramContainer);

            _inputControls[param.Placeholder] = textBox;

            if (isFirst)
            {
                isFirst = false;
                Loaded += (s, e) =>
                {
                    textBox.Focus();
                    textBox.SelectAll();
                };
            }
        }
    }

    private void UpdatePreview()
    {
        string compiled = _snippet.CommandText;

        foreach (var kvp in _inputControls)
        {
            string placeholder = kvp.Key;
            string value = kvp.Value.Text;
            compiled = compiled.Replace(placeholder, value);
        }

        CommandPreviewText.Text = compiled;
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
        DialogResult = false;
        Close();
    }

    private void btnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void btnExecute_Click(object sender, RoutedEventArgs e)
    {
        UpdatePreview();
        FinalCommand = CommandPreviewText.Text;
        DialogResult = true;
        Close();
    }
}
