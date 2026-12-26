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
    private bool _isSaving = false;
    private readonly System.Windows.Threading.DispatcherTimer _autoSaveTimer;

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

        _autoSaveTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _autoSaveTimer.Tick += AutoSaveTimer_Tick;
        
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

    public Task SaveFileAsync() => SaveFileAsync(isAutoSave: false);

    public async Task SaveFileAsync(bool isAutoSave)
    {
        if (_isSaving) return;
        if (EditorText.Text == _originalContent)
        {
            if (!isAutoSave)
            {
                StatusTextBlock.Text = "Aucune modification";
            }
            return;
        }

        _isSaving = true;
        _autoSaveTimer.Stop();
        try
        {
            LoadingOverlay.Visibility = isAutoSave ? Visibility.Collapsed : Visibility.Visible;
            StatusTextBlock.Text = isAutoSave ? "Auto-save..." : "Enregistrement en cours...";

            // Conflict detection: compare current remote content against the version loaded at open/last save
            try
            {
                string currentRemote = await _sftpService.ReadTextFileAsync(_remotePath);
                if (currentRemote != _originalContent)
                {
                    if (isAutoSave)
                    {
                        StatusTextBlock.Text = "⚠ Conflit détecté — auto-save suspendu (cliquez Diff)";
                        return;
                    }

                    var choice = CustomMessageBox.Show(
                        Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow,
                        "Ce fichier a été modifié sur le serveur depuis son ouverture.\n\nOui : Écraser la version du serveur\nNon : Recharger la version du serveur",
                        "Conflit détecté",
                        MessageBoxButton.YesNoCancel,
                        MessageBoxImage.Warning);

                    if (choice == MessageBoxResult.No)
                    {
                        _originalContent = currentRemote;
                        EditorText.Text = currentRemote;
                        _isDirty = false;
                        DirtyStateChanged?.Invoke(this, EventArgs.Empty);
                        StatusTextBlock.Text = "Rechargé depuis le serveur";
                        return;
                    }
                    if (choice != MessageBoxResult.Yes)
                    {
                        StatusTextBlock.Text = "Enregistrement annulé (conflit)";
                        return;
                    }
                }
            }
            catch
            {
                // Ignore read failure during conflict check and let write/sudo fallback handle permissions
            }
            
            await TryWriteFileWithSudoFallbackAsync();
            
            _originalContent = EditorText.Text;
            _isDirty = false;
            DirtyStateChanged?.Invoke(this, EventArgs.Empty);
            FileSaved?.Invoke(this, EventArgs.Empty);
            StatusTextBlock.Text = isAutoSave
                ? $"Auto-enregistré à {DateTime.Now:HH:mm:ss}"
                : $"Enregistré à {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            if (!isAutoSave)
            {
                CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"Erreur lors de l'enregistrement:\n{ex.Message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            StatusTextBlock.Text = "Erreur d'enregistrement";
        }
        finally
        {
            _isSaving = false;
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
        string extension = System.IO.Path.GetExtension(_remotePath).ToLowerInvariant();
        if (string.IsNullOrEmpty(extension)) return;

        var def = HighlightingManager.Instance.GetDefinitionByExtension(extension);
        if (def == null)
        {
            def = extension switch
            {
                ".conf" or ".cfg" or ".ini" or ".env" => HighlightingManager.Instance.GetDefinition("INI")
                    ?? HighlightingManager.Instance.GetDefinitionByExtension(".xml"),
                ".sh" or ".bash" or ".zsh" => HighlightingManager.Instance.GetDefinition("PowerShell"),
                ".yaml" or ".yml" or ".json" => HighlightingManager.Instance.GetDefinition("JavaScript"),
                _ => null
            };
        }

        if (def != null)
        {
            EditorText.SyntaxHighlighting = def;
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

        if (_isDirty && AutoSaveCheckBox?.IsChecked == true && !_isSaving)
        {
            _autoSaveTimer.Stop();
            _autoSaveTimer.Start();
        }
    }

    private async void AutoSaveTimer_Tick(object? sender, EventArgs e)
    {
        _autoSaveTimer.Stop();
        if (_isDirty && AutoSaveCheckBox?.IsChecked == true && !_isSaving)
        {
            await SaveFileAsync(isAutoSave: true);
        }
    }

    private void AutoSaveCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (AutoSaveCheckBox?.IsChecked == true)
        {
            StatusTextBlock.Text = "Auto-Save activé (2s)";
            if (_isDirty)
            {
                _autoSaveTimer.Stop();
                _autoSaveTimer.Start();
            }
        }
        else
        {
            _autoSaveTimer.Stop();
            StatusTextBlock.Text = "Auto-Save désactivé";
        }
    }

    private async void DiffButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            StatusTextBlock.Text = "Calcul du diff...";
            string remoteNow = await _sftpService.ReadTextFileAsync(_remotePath);
            ShowDiffWindow(remoteNow, EditorText.Text);
            StatusTextBlock.Text = "Prêt";
        }
        catch (Exception ex)
        {
            CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"Impossible de lire le fichier distant pour le diff :\n{ex.Message}", "Erreur Diff", MessageBoxButton.OK, MessageBoxImage.Error);
            StatusTextBlock.Text = "Erreur Diff";
        }
    }

    private void ShowDiffWindow(string remoteText, string localText)
    {
        var remoteLines = remoteText.Replace("\r\n", "\n").Split('\n');
        var localLines = localText.Replace("\r\n", "\n").Split('\n');
        int max = Math.Max(remoteLines.Length, localLines.Length);
        int added = 0, removed = 0;

        var panel = new StackPanel();
        for (int i = 0; i < max; i++)
        {
            string? r = i < remoteLines.Length ? remoteLines[i] : null;
            string? l = i < localLines.Length ? localLines[i] : null;

            if (r == l)
            {
                panel.Children.Add(MakeDiffLine($"  {i + 1,4} | {l}", "#94a3b8", "Transparent"));
            }
            else
            {
                if (r != null)
                {
                    removed++;
                    panel.Children.Add(MakeDiffLine($"- {i + 1,4} | {r}", "#fca5a5", "#3b1717"));
                }
                if (l != null)
                {
                    added++;
                    panel.Children.Add(MakeDiffLine($"+ {i + 1,4} | {l}", "#86efac", "#16331e"));
                }
            }
        }

        var win = new Window
        {
            Title = $"Diff local / distant — {FileName} (+{added} / -{removed})",
            Width = 860,
            Height = 560,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Window.GetWindow(this),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 23, 42)),
            Content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = panel,
                Padding = new Thickness(8)
            }
        };
        win.ShowDialog();
    }

    private static TextBlock MakeDiffLine(string text, string fgHex, string bgHex)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            FontSize = 12,
            Padding = new Thickness(6, 1, 6, 1),
            Foreground = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(fgHex)!
        };
        if (bgHex != "Transparent")
        {
            tb.Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(bgHex)!;
        }
        return tb;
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
