using System;
using System.Security;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusTerm.Application.Interfaces;
using ICSharpCode.AvalonEdit.Highlighting;
using NexusTerm.Domain.Security;

namespace NexusTerm.Presentation.Views;

public partial class SftpEditorControl : System.Windows.Controls.UserControl
{
    private readonly ISftpService _sftpService;
    private readonly string _remotePath;
    private readonly SecureString? _connectionPassword;
    private string _originalContent = string.Empty;
    private int _lastSearchIndex = -1;
    private bool _isDirty = false;

    public event EventHandler? DirtyStateChanged;
    public event EventHandler? FileSaved;

    public bool IsDirty => _isDirty;
    public string RemotePath => _remotePath;
    public string FileName => System.IO.Path.GetFileName(_remotePath);

    public SftpEditorControl(ISftpService sftpService, string remotePath, SecureString? password)
    {
        InitializeComponent();
        _sftpService = sftpService;
        _remotePath = remotePath;
        _connectionPassword = password?.Copy();
        if (_connectionPassword != null) _connectionPassword.MakeReadOnly();

        EditorText.TextChanged += EditorText_TextChanged;
        EditorText.TextArea.Caret.PositionChanged += Caret_PositionChanged;
        
        SetupSyntaxHighlighting();
        
        Loaded += async (s, e) => await LoadFileAsync();
    }

    private async Task LoadFileAsync()
    {
        try
        {
            LoadingOverlay.Visibility = Visibility.Visible;
            StatusTextBlock.Text = "Lecture en cours...";
            
            _originalContent = await _sftpService.ReadTextFileAsync(_remotePath);
            EditorText.Text = _originalContent;
            
            _isDirty = false;
            DirtyStateChanged?.Invoke(this, EventArgs.Empty);
            StatusTextBlock.Text = "Prêt";
        }
        catch (Exception ex)
        {
            CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"Erreur lors de l'ouverture:\n{ex.Message}", "Erreur SFTP", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusTextBlock.Text = "Erreur de lecture";
        }
        finally
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
        }
    }

    public async Task SaveFileAsync()
    {
        if (EditorText.Text == _originalContent)
        {
            StatusTextBlock.Text = "Aucune modification";
            return;
        }

        try
        {
            LoadingOverlay.Visibility = Visibility.Visible;
            StatusTextBlock.Text = "Enregistrement en cours...";
            
            await TryWriteFileWithSudoFallbackAsync();
            
            _originalContent = EditorText.Text;
            _isDirty = false;
            DirtyStateChanged?.Invoke(this, EventArgs.Empty);
            FileSaved?.Invoke(this, EventArgs.Empty);
            StatusTextBlock.Text = $"Enregistré à {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"Erreur lors de l'enregistrement:\n{ex.Message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusTextBlock.Text = "Erreur d'enregistrement";
        }
        finally
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private async Task TryWriteFileWithSudoFallbackAsync()
    {
        try
        {
            await _sftpService.WriteTextFileAsync(_remotePath, EditorText.Text);
        }
        catch (Exception ex) when (IsPermissionError(ex))
        {
            try 
            {
                string? pass = _connectionPassword != null ? _connectionPassword.ToNormalString() : null;
                await _sftpService.WriteTextFileAsync(_remotePath, EditorText.Text, pass);
            }
            catch (UnauthorizedAccessException) 
            {
                var prompt = new PromptWindow("Élévation requise", "Le mot de passe de session n'a pas fonctionné pour sudo. Entrez votre mot de passe sudo :", "");
                if (prompt.ShowDialog() == true && !string.IsNullOrEmpty(prompt.ResponseText))
                {
                    await _sftpService.WriteTextFileAsync(_remotePath, EditorText.Text, prompt.ResponseText);
                }
                else
                {
                    throw new Exception("Enregistrement annulé. Droits insuffisants et pas de sudo fourni.");
                }
            }
        }
    }

    private bool IsPermissionError(Exception ex)
    {
        if (ex is Renci.SshNet.Common.SftpPermissionDeniedException) return true;
        string msg = ex.Message.ToLower();
        return msg.Contains("permission denied") || msg.Contains("access denied") || msg.Contains("failure") || msg.Contains("forbidden");
    }

    private void SetupSyntaxHighlighting()
    {
        string extension = System.IO.Path.GetExtension(_remotePath);
        if (!string.IsNullOrEmpty(extension))
        {
            var def = HighlightingManager.Instance.GetDefinitionByExtension(extension);
            if (def != null)
            {
                EditorText.SyntaxHighlighting = def;
            }
        }
    }

    private void EditorText_TextChanged(object? sender, EventArgs e)
    {
        bool wasDirty = _isDirty;
        _isDirty = EditorText.Text != _originalContent;
        if (wasDirty != _isDirty)
        {
            DirtyStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Caret_PositionChanged(object? sender, EventArgs e)
    {
        LineColTextBlock.Text = $"Ln {EditorText.TextArea.Caret.Line}, Col {EditorText.TextArea.Caret.Column}";
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e) => await SaveFileAsync();

    private void SaveLocalButton_Click(object sender, RoutedEventArgs e)
    {
        var saveFileDialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = FileName,
            Filter = "Tous les fichiers (*.*)|*.*",
            DefaultExt = System.IO.Path.GetExtension(FileName)
        };

        if (saveFileDialog.ShowDialog() == true)
        {
            try
            {
                System.IO.File.WriteAllText(saveFileDialog.FileName, EditorText.Text);
                StatusTextBlock.Text = $"Sauvegardé localement à {DateTime.Now:HH:mm:ss}";
            }
            catch (Exception ex)
            {
                CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"Erreur lors de la sauvegarde locale :\n{ex.Message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void ReloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isDirty)
        {
            var result = CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, "Voulez-vous annuler vos modifications et recharger le fichier ?", "Recharger", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
        }

        try
        {
            await LoadFileAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ReloadButton_Click Exception: {ex}");
            // Message box is already shown inside LoadFileAsync if it fails, but this catches catastrophic outer errors
        }
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e) => ToggleSearchBar();
    
    private void ToggleSearchBar()
    {
        if (SearchBar.Visibility == Visibility.Visible)
        {
            SearchBar.Visibility = Visibility.Collapsed;
            EditorText.Focus();
        }
        else
        {
            SearchBar.Visibility = Visibility.Visible;
            SearchTextBox.Focus();
            SearchTextBox.SelectAll();
        }
    }

    private void CloseSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBar.Visibility = Visibility.Collapsed;
        EditorText.Focus();
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _lastSearchIndex = -1;
        UpdateSearchResultCount();
    }

    private void SearchTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            if (Keyboard.Modifiers == ModifierKeys.Shift) FindPrevious();
            else FindNext();
        }
        else if (e.Key == System.Windows.Input.Key.Escape)
        {
            e.Handled = true;
            SearchBar.Visibility = Visibility.Collapsed;
            EditorText.Focus();
        }
    }

    private void SearchNext_Click(object sender, RoutedEventArgs e) => FindNext();
    private void SearchPrev_Click(object sender, RoutedEventArgs e) => FindPrevious();

    private void FindNext()
    {
        string query = SearchTextBox.Text;
        if (string.IsNullOrEmpty(query)) return;
        string text = EditorText.Text;
        int startIndex = _lastSearchIndex + 1;
        if (startIndex >= text.Length) startIndex = 0;
        int index = text.IndexOf(query, startIndex, StringComparison.OrdinalIgnoreCase);
        if (index < 0 && startIndex > 0) index = text.IndexOf(query, 0, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            _lastSearchIndex = index;
            EditorText.Focus();
            EditorText.Select(index, query.Length);
            var location = EditorText.Document.GetLocation(index);
            EditorText.ScrollTo(location.Line, location.Column);
        }
        else StatusTextBlock.Text = "Aucun résultat";
    }

    private void FindPrevious()
    {
        string query = SearchTextBox.Text;
        if (string.IsNullOrEmpty(query)) return;
        string text = EditorText.Text;
        int startIndex = _lastSearchIndex - 1;
        if (startIndex < 0) startIndex = text.Length - 1;
        int index = text.LastIndexOf(query, startIndex, StringComparison.OrdinalIgnoreCase);
        if (index < 0) index = text.LastIndexOf(query, text.Length - 1, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            _lastSearchIndex = index;
            EditorText.Focus();
            EditorText.Select(index, query.Length);
            var location = EditorText.Document.GetLocation(index);
            EditorText.ScrollTo(location.Line, location.Column);
        }
        else StatusTextBlock.Text = "Aucun résultat";
    }

    private void UpdateSearchResultCount()
    {
        string query = SearchTextBox.Text;
        if (string.IsNullOrEmpty(query)) { SearchResultsText.Text = ""; return; }
        string text = EditorText.Text;
        int count = 0; int idx = 0;
        while ((idx = text.IndexOf(query, idx, StringComparison.OrdinalIgnoreCase)) >= 0) { count++; idx += query.Length; }
        SearchResultsText.Text = count > 0 ? $"{count} résultat(s)" : "Aucun résultat";
    }

    private async void EditorText_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == System.Windows.Input.Key.S) { e.Handled = true; await SaveFileAsync(); }
            else if (e.Key == System.Windows.Input.Key.F) { e.Handled = true; ToggleSearchBar(); }
        }
    }


}
