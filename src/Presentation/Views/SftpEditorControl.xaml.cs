using System;
using System.ComponentModel;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Search;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Security;
using NexusTerm.Presentation.Editor;

namespace NexusTerm.Presentation.Views;

public partial class SftpEditorControl : System.Windows.Controls.UserControl, IDisposable
{
    private const double DefaultFontSize = 13.0;
    private const double MinFontSize = 9.0;
    private const double MaxFontSize = 32.0;
    private const long TailMaxBytes = 128 * 1024;

    private readonly ISftpService _sftpService;
    private readonly string _remotePath;
    private readonly SecureString? _connectionPassword;
    private readonly SearchPanel _searchPanel;
    private readonly System.Windows.Threading.DispatcherTimer _autoSaveTimer;
    private readonly System.Windows.Threading.DispatcherTimer _tailTimer;
    private CancellationTokenSource? _loadCts;
    private string _originalContent = string.Empty;
    private string _loadedEncodingName = "utf-8";
    private bool _loadedHasBom;
    private string _loadedLineEnding = "\n";
    private string _currentLineEnding = "\n";
    private long _loadedLength;
    private DateTime _loadedLastWriteTimeUtc;
    private bool _isDirty = false;
    private bool _isSaving = false;
    private bool _isTailMode = false;
    private bool _isTailRefreshing = false;
    private bool _hasLoaded = false;
    private bool _disposed = false;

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
        if (_connectionPassword != null)
        {
            _connectionPassword.MakeReadOnly();
        }

        EditorText.FontSize = DefaultFontSize;
        EditorText.Options.HighlightCurrentLine = true;
        EditorText.Options.CutCopyWholeLine = true;

        _searchPanel = SearchPanel.Install(EditorText);

        EditorText.TextChanged += EditorText_TextChanged;
        EditorText.TextArea.Caret.PositionChanged += Caret_PositionChanged;
        EditorText.TextArea.SelectionChanged += Selection_Changed;
        if (EditorText.Document?.UndoStack != null)
        {
            EditorText.Document.UndoStack.PropertyChanged += UndoStack_PropertyChanged;
        }

        RemotePathTextBlock.Text = _remotePath;
        RemotePathTextBlock.ToolTip = _remotePath;

        SetupSyntaxHighlighting();
        UpdateUndoRedoButtons();
        UpdateZoomIndicator();
        UpdateEncodingIndicator();
        UpdateLineEndingIndicator();

        _autoSaveTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _autoSaveTimer.Tick += AutoSaveTimer_Tick;

        _tailTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _tailTimer.Tick += TailTimer_Tick;

        Loaded += SftpEditorControl_Loaded;
    }

    private async void SftpEditorControl_Loaded(object sender, RoutedEventArgs e)
    {
        if (_hasLoaded)
        {
            return;
        }

        _hasLoaded = true;
        await LoadFileAsync();
    }

    private async Task LoadFileAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        CancellationToken token = _loadCts.Token;

        try
        {
            LoadingOverlay.Visibility = Visibility.Visible;
            StatusTextBlock.Text = GetLocalizedString("Editor_Msg_Reading", "Lecture en cours...");

            RemoteTextDocument doc = await _sftpService.ReadTextDocumentAsync(_remotePath, token);
            if (_disposed || token.IsCancellationRequested)
            {
                return;
            }

            ApplyLoadedDocument(doc);
            EditorText.Text = _originalContent;
            SetupSyntaxHighlighting(GetFirstLine(_originalContent));
            UpdateEncodingIndicator();
            UpdateLineEndingIndicator();
            UpdateUndoRedoButtons();

            _isDirty = false;
            DirtyStateChanged?.Invoke(this, EventArgs.Empty);
            StatusTextBlock.Text = GetLocalizedString("Common_Ready", "Prêt");
            EditorText.Focus();
        }
        catch (OperationCanceledException) when (_disposed || token.IsCancellationRequested)
        {
            // Cancelled by reload or control disposal.
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("exceeds the maximum editable limit", StringComparison.OrdinalIgnoreCase))
        {
            if (!_disposed)
            {
                var choice = CustomMessageBox.Show(
                    Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow,
                    $"Ce fichier dépasse la taille maximale éditable.\n{ex.Message}\n\nVoulez-vous ouvrir les derniers 128 Ko en mode Live Tail (lecture seule) ?",
                    "Fichier volumineux",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (choice == MessageBoxResult.Yes)
                {
                    TailToggle.IsChecked = true;
                }
                else
                {
                    StatusTextBlock.Text = "Fichier trop volumineux";
                }
            }
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"Erreur lors de l'ouverture:\n{ex.Message}", "Erreur SFTP", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusTextBlock.Text = GetLocalizedString("Editor_Msg_ReadError", "Erreur de lecture");
            }
        }
        finally
        {
            if (!_disposed)
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void ApplyLoadedDocument(RemoteTextDocument doc)
    {
        _originalContent = doc.Content;
        _loadedEncodingName = doc.EncodingName;
        _loadedHasBom = doc.HasBom;
        _loadedLineEnding = doc.LineEnding;
        _currentLineEnding = doc.LineEnding;
        _loadedLength = doc.Length;
        _loadedLastWriteTimeUtc = doc.LastWriteTimeUtc;
    }

    public Task<bool> SaveFileAsync() => SaveFileAsync(isAutoSave: false);

    public async Task<bool> SaveFileAsync(bool isAutoSave)
    {
        if (_isSaving)
        {
            if (!isAutoSave)
            {
                StatusTextBlock.Text = GetLocalizedString("Editor_Msg_SaveInProgress", "Enregistrement déjà en cours, réessayez");
            }
            return false;
        }
        if (_isTailMode)
        {
            if (!isAutoSave)
            {
                StatusTextBlock.Text = GetLocalizedString("Editor_Msg_TailReadOnly", "Mode Live Tail (lecture seule)");
            }
            return false;
        }
        string contentToSave = EditorText.Text;
        string lineEndingToSave = _currentLineEnding;
        if (contentToSave == _originalContent && lineEndingToSave == _loadedLineEnding)
        {
            if (!isAutoSave)
            {
                StatusTextBlock.Text = GetLocalizedString("Editor_Msg_NoChanges", "Aucune modification");
            }
            return true;
        }

        _isSaving = true;
        _autoSaveTimer.Stop();
        try
        {
            LoadingOverlay.Visibility = isAutoSave ? Visibility.Collapsed : Visibility.Visible;
            StatusTextBlock.Text = isAutoSave ? "Auto-save..." : GetLocalizedString("Editor_Msg_Saving", "Enregistrement en cours...");

            // Lightweight conflict detection: stat first, download only when metadata changed.
            try
            {
                FileDetailsDto details = await _sftpService.GetFileDetailsAsync(_remotePath);
                bool metadataChanged = details.Length != _loadedLength
                    || details.LastWriteTime.ToUniversalTime() != _loadedLastWriteTimeUtc;

                if (metadataChanged)
                {
                    RemoteTextDocument currentRemote = await _sftpService.ReadTextDocumentAsync(_remotePath);
                    if (currentRemote.Content != _originalContent || currentRemote.LineEnding != _loadedLineEnding)
                    {
                        if (isAutoSave)
                        {
                            StatusTextBlock.Text = "⚠ Conflit détecté — auto-save suspendu (cliquez Diff)";
                            return false;
                        }

                        string? metadataNote = currentRemote.LineEnding != lineEndingToSave
                            ? $"Fin de ligne différente : distant {FormatLineEnding(currentRemote.LineEnding)} / local {FormatLineEnding(lineEndingToSave)}"
                            : null;
                        var diffWindow = new DiffViewerWindow(FileName, currentRemote.Content, contentToSave, showConflictActions: true, metadataNote: metadataNote)
                        {
                            Owner = Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow,
                            WindowStartupLocation = WindowStartupLocation.CenterOwner
                        };
                        diffWindow.ShowDialog();

                        if (diffWindow.Resolution == DiffResolution.UseRemote)
                        {
                            ApplyLoadedDocument(currentRemote);
                            EditorText.Text = _originalContent;
                            SetupSyntaxHighlighting(GetFirstLine(_originalContent));
                            UpdateEncodingIndicator();
                            UpdateLineEndingIndicator();
                            _isDirty = false;
                            DirtyStateChanged?.Invoke(this, EventArgs.Empty);
                            StatusTextBlock.Text = "Rechargé depuis le serveur";
                            return false;
                        }
                        if (diffWindow.Resolution != DiffResolution.UseLocal)
                        {
                            StatusTextBlock.Text = "Enregistrement annulé (conflit)";
                            return false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (isAutoSave)
                {
                    StatusTextBlock.Text = $"⚠ Vérification distante échouée — auto-save suspendu ({ex.Message})";
                    return false;
                }

                var overwrite = CustomMessageBox.Show(
                    Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow,
                    $"Impossible de vérifier la version distante avant l'enregistrement :\n{ex.Message}\n\nVoulez-vous écraser le fichier sur le serveur quand même ?",
                    "Vérification impossible",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (overwrite != MessageBoxResult.Yes)
                {
                    StatusTextBlock.Text = "Enregistrement annulé (vérification impossible)";
                    return false;
                }
            }

            var docToSave = new RemoteTextDocument
            {
                Content = contentToSave,
                EncodingName = _loadedEncodingName,
                HasBom = _loadedHasBom,
                LineEnding = lineEndingToSave,
                Length = _loadedLength,
                LastWriteTimeUtc = _loadedLastWriteTimeUtc
            };

            await TryWriteFileWithSudoFallbackAsync(docToSave, CancellationToken.None);

            _originalContent = contentToSave;
            _loadedLineEnding = lineEndingToSave;

            try
            {
                FileDetailsDto updatedDetails = await _sftpService.GetFileDetailsAsync(_remotePath);
                _loadedLength = updatedDetails.Length;
                _loadedLastWriteTimeUtc = updatedDetails.LastWriteTime.ToUniversalTime();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Post-save stat refresh failed: {ex.Message}");
                _loadedLength = RemoteTextDocument.Encode(docToSave).LongLength;
            }

            bool wasDirty = _isDirty;
            _isDirty = EditorText.Text != _originalContent || _currentLineEnding != _loadedLineEnding;
            if (wasDirty != _isDirty)
            {
                DirtyStateChanged?.Invoke(this, EventArgs.Empty);
            }
            FileSaved?.Invoke(this, EventArgs.Empty);
            string time = DateTime.Now.ToString("HH:mm:ss");
            StatusTextBlock.Text = isAutoSave
                ? string.Format(GetLocalizedString("Editor_Msg_AutoSavedAt", "Auto-enregistré à {0}"), time)
                : string.Format(GetLocalizedString("Editor_Msg_SavedAt", "Enregistré à {0}"), time);
            return true;
        }
        catch (Exception ex)
        {
            if (!isAutoSave)
            {
                CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"Erreur lors de l'enregistrement:\n{ex.Message}", "Erreur", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            StatusTextBlock.Text = GetLocalizedString("Editor_Msg_SaveError", "Erreur d'enregistrement");
            return false;
        }
        finally
        {
            _isSaving = false;
            LoadingOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private async Task TryWriteFileWithSudoFallbackAsync(RemoteTextDocument docToSave, CancellationToken cancellationToken)
    {
        try
        {
            await _sftpService.WriteTextDocumentAsync(_remotePath, docToSave, sudoPassword: null, atomic: true, createBackup: false, cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (IsPermissionError(ex))
        {
            try
            {
                string? pass = _connectionPassword != null ? _connectionPassword.ToNormalString() : null;
                await _sftpService.WriteTextDocumentAsync(_remotePath, docToSave, pass, atomic: true, createBackup: false, cancellationToken: cancellationToken);
            }
            catch (UnauthorizedAccessException)
            {
                var prompt = new PromptWindow("Élévation requise", "Le mot de passe de session n'a pas fonctionné pour sudo. Entrez votre mot de passe sudo :", "");
                if (prompt.ShowDialog() == true && !string.IsNullOrEmpty(prompt.ResponseText))
                {
                    await _sftpService.WriteTextDocumentAsync(_remotePath, docToSave, prompt.ResponseText, atomic: true, createBackup: false, cancellationToken: cancellationToken);
                }
                else
                {
                    throw new InvalidOperationException("Enregistrement annulé. Droits insuffisants et pas de sudo fourni.");
                }
            }
        }
    }

    private static bool IsPermissionError(Exception ex)
    {
        if (ex is RemotePermissionDeniedException)
        {
            return true;
        }

        string msg = ex.Message.ToLowerInvariant();
        return msg.Contains("permission denied") || msg.Contains("access denied") || msg.Contains("forbidden");
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        if (disposing)
        {
            Loaded -= SftpEditorControl_Loaded;
            _loadCts?.Cancel();
            _loadCts?.Dispose();
            _loadCts = null;
            _autoSaveTimer.Stop();
            _autoSaveTimer.Tick -= AutoSaveTimer_Tick;
            _tailTimer.Stop();
            _tailTimer.Tick -= TailTimer_Tick;
            EditorText.TextChanged -= EditorText_TextChanged;
            EditorText.TextArea.Caret.PositionChanged -= Caret_PositionChanged;
            EditorText.TextArea.SelectionChanged -= Selection_Changed;
            if (EditorText.Document?.UndoStack != null)
            {
                EditorText.Document.UndoStack.PropertyChanged -= UndoStack_PropertyChanged;
            }
            _searchPanel.Uninstall();
            _connectionPassword?.Dispose();
        }
        _disposed = true;
    }

    private void SetupSyntaxHighlighting(string? firstLine = null)
    {
        IHighlightingDefinition? def = SyntaxHighlightingResolver.Resolve(_remotePath, firstLine);

        if (def != null)
        {
            EditorText.SyntaxHighlighting = def;
            SyntaxTextBlock.Text = def.Name;
        }
        else
        {
            EditorText.SyntaxHighlighting = null;
            SyntaxTextBlock.Text = GetLocalizedString("Editor_PlainText", "Plain Text");
        }
    }

    private static string? GetFirstLine(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        int idx = content.AsSpan().IndexOfAny('\r', '\n');
        return idx >= 0 ? content[..idx] : content;
    }

    private void EditorText_TextChanged(object? sender, EventArgs e)
    {
        UpdateDirtyAndScheduleAutoSave();
        UpdateUndoRedoButtons();
    }

    private void UpdateDirtyAndScheduleAutoSave()
    {
        if (_isTailMode)
        {
            return;
        }

        bool wasDirty = _isDirty;
        _isDirty = EditorText.Text != _originalContent || _currentLineEnding != _loadedLineEnding;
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

    private void UndoStack_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        UpdateUndoRedoButtons();
    }

    private void UpdateUndoRedoButtons()
    {
        UndoButton.IsEnabled = EditorText.CanUndo;
        RedoButton.IsEnabled = EditorText.CanRedo;
    }

    private void UndoButton_Click(object sender, RoutedEventArgs e)
    {
        if (EditorText.CanUndo)
        {
            EditorText.Undo();
        }
    }

    private void RedoButton_Click(object sender, RoutedEventArgs e)
    {
        if (EditorText.CanRedo)
        {
            EditorText.Redo();
        }
    }

    private void WordWrapToggle_Changed(object sender, RoutedEventArgs e)
    {
        EditorText.WordWrap = WordWrapToggle.IsChecked == true;
    }

    private void WhitespaceToggle_Changed(object sender, RoutedEventArgs e)
    {
        bool show = WhitespaceToggle.IsChecked == true;
        EditorText.Options.ShowSpaces = show;
        EditorText.Options.ShowTabs = show;
    }

    private async void AutoSaveTimer_Tick(object? sender, EventArgs e)
    {
        _autoSaveTimer.Stop();
        if (_isDirty && AutoSaveCheckBox?.IsChecked == true && !_isSaving && !_isTailMode)
        {
            await SaveFileAsync(isAutoSave: true);
        }
    }

    private void AutoSaveCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (AutoSaveCheckBox?.IsChecked == true)
        {
            StatusTextBlock.Text = "Auto-Save activé (2s)";
            if (_isDirty && !_isTailMode)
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
        if (InlineDiffPanel.Visibility == Visibility.Visible)
        {
            CloseInlineDiff();
            return;
        }

        try
        {
            StatusTextBlock.Text = "Calcul du diff...";
            string remoteNow = await _sftpService.ReadTextFileAsync(_remotePath);
            if (_disposed)
            {
                return;
            }

            var diffResult = NexusTerm.Application.Services.TextDiffService.Compute(remoteNow, EditorText.Text);
            InlineDiffListBox.ItemsSource = DiffViewerWindow.BuildSideBySideRows(diffResult.Lines, out _);
            InlineDiffAddedText.Text = $"+{diffResult.AddedCount}";
            InlineDiffRemovedText.Text = $"-{diffResult.RemovedCount}";
            InlineDiffNoteText.Text = diffResult.AddedCount == 0 && diffResult.RemovedCount == 0
                ? "Contenu identique (aucune différence de texte — vérifiez fin de ligne / encodage)."
                : string.Empty;

            EditorText.Visibility = Visibility.Collapsed;
            InlineDiffPanel.Visibility = Visibility.Visible;
            StatusTextBlock.Text = GetLocalizedString("Common_Ready", "Prêt");
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, $"Impossible de lire le fichier distant pour le diff :\n{ex.Message}", "Erreur Diff", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusTextBlock.Text = "Erreur Diff";
            }
        }
    }

    private void CloseInlineDiff_Click(object sender, RoutedEventArgs e) => CloseInlineDiff();

    private void CloseInlineDiff()
    {
        InlineDiffPanel.Visibility = Visibility.Collapsed;
        EditorText.Visibility = Visibility.Visible;
        EditorText.Focus();
    }

    private async void ValidateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isDirty)
        {
            StatusTextBlock.Text = GetLocalizedString("Editor_Msg_SaveBeforeValidate", "Enregistrez le fichier avant de valider la syntaxe");
            return;
        }

        ValidateButton.IsEnabled = false;
        CancellationToken token = _loadCts?.Token ?? CancellationToken.None;
        try
        {
            StatusTextBlock.Text = GetLocalizedString("Editor_Msg_Validating", "Validation en cours...");
            var result = await _sftpService.ValidateRemoteFileAsync(_remotePath, token);
            if (_disposed || token.IsCancellationRequested)
            {
                return;
            }

            if (result is null)
            {
                StatusTextBlock.Text = GetLocalizedString("Editor_Msg_ValidateUnavailable", "Validation indisponible pour ce fichier");
            }
            else if (result.Value.Success)
            {
                StatusTextBlock.Text = GetLocalizedString("Editor_Msg_ValidateOk", "Syntaxe valide");
            }
            else
            {
                StatusTextBlock.Text = GetLocalizedString("Editor_Msg_ValidateError", "Erreur de syntaxe");
                string output = string.IsNullOrWhiteSpace(result.Value.Output)
                    ? "Aucun détail retourné par le validateur."
                    : result.Value.Output.Trim();
                CustomMessageBox.Show(
                    Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow,
                    output,
                    $"Erreur de syntaxe — {FileName}",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        catch (OperationCanceledException) when (_disposed || token.IsCancellationRequested)
        {
            // Cancelled during reload or disposal.
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                StatusTextBlock.Text = "Erreur de validation";
                CustomMessageBox.Show(
                    Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow,
                    $"Impossible de valider le fichier :\n{ex.Message}",
                    "Erreur Validation",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            if (!_disposed)
            {
                ValidateButton.IsEnabled = true;
            }
        }
    }

    private async void TailToggle_Checked(object sender, RoutedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if (_isDirty)
        {
            var result = CustomMessageBox.Show(
                Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow,
                "Des modifications non enregistrées seront remplacées par le mode Live Tail.\nContinuer ?",
                "Mode Live Tail",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
            {
                TailToggle.IsChecked = false;
                return;
            }
        }

        _isTailMode = true;
        _autoSaveTimer.Stop();
        EditorText.IsReadOnly = true;
        SaveButton.IsEnabled = false;
        SaveLocalButton.IsEnabled = false;
        ValidateButton.IsEnabled = false;
        AutoSaveCheckBox.IsEnabled = false;
        _isDirty = false;
        DirtyStateChanged?.Invoke(this, EventArgs.Empty);

        await RefreshTailAsync();
        if (_disposed || !_isTailMode)
        {
            return;
        }

        _tailTimer.Start();
    }

    private async void TailToggle_Unchecked(object sender, RoutedEventArgs e)
    {
        if (!_isTailMode)
        {
            return;
        }

        _isTailMode = false;
        _tailTimer.Stop();
        EditorText.IsReadOnly = false;
        SaveButton.IsEnabled = true;
        SaveLocalButton.IsEnabled = true;
        ValidateButton.IsEnabled = true;
        AutoSaveCheckBox.IsEnabled = true;

        if (!_disposed)
        {
            await LoadFileAsync();
        }
    }

    private async void TailTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isTailMode || _disposed || _isTailRefreshing)
        {
            return;
        }

        await RefreshTailAsync();
    }

    private async Task RefreshTailAsync()
    {
        if (_isTailRefreshing || _disposed || !_isTailMode)
        {
            return;
        }

        _isTailRefreshing = true;
        CancellationToken token = _loadCts?.Token ?? CancellationToken.None;
        try
        {
            string tailText = await _sftpService.ReadTailTextAsync(_remotePath, TailMaxBytes, token);
            if (_disposed || !_isTailMode || token.IsCancellationRequested)
            {
                return;
            }

            if (tailText != _originalContent || EditorText.Text != tailText)
            {
                bool isNearBottom = EditorText.VerticalOffset + EditorText.ViewportHeight >= EditorText.ExtentHeight - 30;
                _originalContent = tailText;
                EditorText.Text = tailText;
                SetupSyntaxHighlighting(GetFirstLine(tailText));
                if (isNearBottom)
                {
                    EditorText.ScrollToEnd();
                }
            }

            _isDirty = false;
            StatusTextBlock.Text = $"Live Tail (128 Ko) — {DateTime.Now:HH:mm:ss}";
        }
        catch (OperationCanceledException) when (_disposed || token.IsCancellationRequested)
        {
            // Cancelled during reload or disposal.
        }
        catch (Exception ex)
        {
            if (!_disposed && _isTailMode)
            {
                StatusTextBlock.Text = $"Erreur Live Tail : {ex.Message}";
            }
        }
        finally
        {
            _isTailRefreshing = false;
        }
    }

    private void Caret_PositionChanged(object? sender, EventArgs e)
    {
        LineColTextBlock.Text = $"Ln {EditorText.TextArea.Caret.Line}, Col {EditorText.TextArea.Caret.Column}";
    }

    private void Selection_Changed(object? sender, EventArgs e)
    {
        int length = EditorText.SelectionLength;
        if (length > 0)
        {
            string label = GetLocalizedString("Editor_Selection", "{0} sel.");
            SelectionTextBlock.Text = label.Contains("{0}")
                ? string.Format(label, length)
                : $"{length} {label}";
            SelectionTextBlock.Visibility = Visibility.Visible;
        }
        else
        {
            SelectionTextBlock.Text = string.Empty;
            SelectionTextBlock.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateEncodingIndicator()
    {
        string label = _loadedEncodingName.ToLowerInvariant() switch
        {
            "utf-8" => "UTF-8",
            "utf-16" => "UTF-16",
            "utf-16be" => "UTF-16 BE",
            _ => _loadedEncodingName.ToUpperInvariant()
        };
        EncodingTextBlock.Text = _loadedHasBom ? $"{label} BOM" : label;
    }

    private void UpdateLineEndingIndicator()
    {
        LineEndingTextBlock.Text = FormatLineEnding(_currentLineEnding);
    }

    private static string FormatLineEnding(string lineEnding) => lineEnding switch
    {
        "\r\n" => "CRLF",
        "\r" => "CR",
        _ => "LF"
    };

    private void LineEndingTextBlock_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isTailMode)
        {
            return;
        }

        _currentLineEnding = _currentLineEnding == "\r\n" ? "\n" : "\r\n";
        UpdateLineEndingIndicator();
        UpdateDirtyAndScheduleAutoSave();
    }

    private void UpdateZoomIndicator()
    {
        int percent = (int)Math.Round(EditorText.FontSize / DefaultFontSize * 100.0);
        ZoomButton.Content = $"{percent}%";
    }

    private void AdjustZoom(double delta)
    {
        double next = Math.Clamp(EditorText.FontSize + delta, MinFontSize, MaxFontSize);
        if (Math.Abs(next - EditorText.FontSize) > 0.01)
        {
            EditorText.FontSize = next;
            UpdateZoomIndicator();
        }
    }

    private void ResetZoom()
    {
        EditorText.FontSize = DefaultFontSize;
        UpdateZoomIndicator();
    }

    private void ZoomButton_Click(object sender, RoutedEventArgs e) => ResetZoom();

    private void EditorText_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            AdjustZoom(e.Delta > 0 ? 1.0 : -1.0);
        }
    }

    private void PromptGoToLine()
    {
        int lineCount = EditorText.Document?.LineCount ?? 1;
        string title = GetLocalizedString("Editor_GoToLine", "Go to Line");
        string message = $"{title} (1 - {lineCount}):";
        var prompt = new PromptWindow(title, message, EditorText.TextArea.Caret.Line.ToString())
        {
            Owner = Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow
        };

        if (prompt.ShowDialog() == true && int.TryParse(prompt.ResponseText.Trim(), out int targetLine))
        {
            targetLine = Math.Clamp(targetLine, 1, lineCount);
            EditorText.TextArea.Caret.Line = targetLine;
            EditorText.TextArea.Caret.Column = 1;
            EditorText.ScrollToLine(targetLine);
            EditorText.Focus();
        }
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
        if (_isTailMode)
        {
            await RefreshTailAsync();
            return;
        }

        if (_isDirty)
        {
            var result = CustomMessageBox.Show(Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow, "Voulez-vous annuler vos modifications et recharger le fichier ?", "Recharger", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes)
            {
                return;
            }
        }

        try
        {
            await LoadFileAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ReloadButton_Click Exception: {ex}");
        }
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        _searchPanel.Open();
    }

    private async void EditorText_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.S:
                e.Handled = true;
                await SaveFileAsync();
                break;
            case Key.F:
                e.Handled = true;
                _searchPanel.Open();
                break;
            case Key.G:
                e.Handled = true;
                PromptGoToLine();
                break;
            case Key.OemPlus:
            case Key.Add:
                e.Handled = true;
                AdjustZoom(1.0);
                break;
            case Key.OemMinus:
            case Key.Subtract:
                e.Handled = true;
                AdjustZoom(-1.0);
                break;
            case Key.D0:
            case Key.NumPad0:
                e.Handled = true;
                ResetZoom();
                break;
        }
    }

    private string GetLocalizedString(string key, string fallback)
    {
        return TryFindResource(key) as string ?? fallback;
    }
}
