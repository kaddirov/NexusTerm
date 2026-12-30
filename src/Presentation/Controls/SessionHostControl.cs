using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Forms.Integration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Wpf;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;
using NexusTerm.Domain.Security;
using NexusTerm.Presentation.Services;
using NexusTerm.Presentation.ViewModels;
using WinForms = System.Windows.Forms;

namespace NexusTerm.Presentation.Controls;

/// <summary>
/// Hosts remote sessions. For native terminals (SSH), renders a WPF-based
/// terminal with monospace font. For embedded windows (RDP), uses
/// WindowsFormsHost with a Panel container.
/// </summary>
public sealed partial class SessionHostControl : ContentControl
{
    // ─────────────────────────────────────────────────────────────────
    // Dependency Properties
    // ─────────────────────────────────────────────────────────────────

    public static readonly DependencyProperty HostProperty = DependencyProperty.Register(
        nameof(Host), typeof(ISessionHost), typeof(SessionHostControl),
        new PropertyMetadata(null, OnHostChanged));

    public ISessionHost? Host
    {
        get => (ISessionHost?)GetValue(HostProperty);
        set => SetValue(HostProperty, value);
    }

    /// <summary>
    /// Identifies the Settings dependency property.
    /// </summary>
    public static readonly DependencyProperty SettingsProperty = DependencyProperty.Register(
        nameof(Settings), typeof(AppSettings), typeof(SessionHostControl),
        new PropertyMetadata(null, OnSettingsChanged));

    /// <summary>
    /// Gets or sets the application settings.
    /// </summary>
    public AppSettings? Settings
    {
        get => (AppSettings?)GetValue(SettingsProperty);
        set => SetValue(SettingsProperty, value);
    }

    private static void OnSettingsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SessionHostControl control && e.NewValue is AppSettings newSettings)
        {
            control._currentSettings = newSettings;
            control.ApplyTerminalSettings(newSettings);
        }
    }

    private static string NormalizeHexColor(string? hex, string defaultHex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return defaultHex;
        }

        hex = hex.Trim();
        if (hex.StartsWith("#") && hex.Length == 9)
        {
            // #AARRGGBB -> #RRGGBB
            return "#" + hex.Substring(3);
        }
        if (!hex.StartsWith("#") && (hex.Length == 6 || hex.Length == 8))
        {
            return "#" + (hex.Length == 8 ? hex.Substring(2) : hex);
        }
        return hex;
    }

    /// <summary>
    /// Dynamically applies SSH font, size, scrollback, and color themes to the active WebView terminal session.
    /// </summary>
    public async void ApplyTerminalSettings(AppSettings? settings)
    {
        if (settings == null)
        {
            return;
        }

        _currentSettings = settings;

        // Synchronize WPF control background color to eliminate black border flicker
        try
        {
            string bgHex = NormalizeHexColor(settings.Ssh.BackgroundColor, "#0d1117");
            var bgColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(bgHex);
            this.Background = new SolidColorBrush(bgColor);
            if (_webView != null)
            {
                _webView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(bgColor.A, bgColor.R, bgColor.G, bgColor.B);
            }
        }
        catch
        {
            // Ignore parse failures on invalid user-typed colors
        }

        if (!_isTerminalReady || _webView?.CoreWebView2 == null)
        {
            return;
        }

        try
        {
            string fg = NormalizeHexColor(settings.Ssh.ForegroundColor, "#c9d1d9");
            string bg = NormalizeHexColor(settings.Ssh.BackgroundColor, "#0d1117");
            string font = settings.Ssh.FontFamily;
            int size = settings.Ssh.FontSize;
            int scrollback = settings.Ssh.Scrollback > 0 ? settings.Ssh.Scrollback : 20000;

            var ansiColors = new
            {
                green = NormalizeHexColor(settings.Ssh.AnsiGreen, "#7EE787"),
                blue = NormalizeHexColor(settings.Ssh.AnsiBlue, "#58A6FF"),
                red = NormalizeHexColor(settings.Ssh.AnsiRed, "#FF7B72"),
                yellow = NormalizeHexColor(settings.Ssh.AnsiYellow, "#F2CC60"),
                cyan = NormalizeHexColor(settings.Ssh.AnsiCyan, "#79C0FF"),
                magenta = NormalizeHexColor(settings.Ssh.AnsiMagenta, "#BC8CFF")
            };

            static string Js(object? value) =>
                System.Text.Json.JsonSerializer.Serialize(value);

            await _webView.CoreWebView2.ExecuteScriptAsync(
                $"if (window.updateTerminalSettings) window.updateTerminalSettings({Js(font)}, {size}, {Js(bg)}, {Js(fg)}, {scrollback}, {Js(ansiColors)});");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ApplyTerminalSettings Exception: {ex.Message}");
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Native terminal UI elements
    private WebView2? _webView;
    private readonly StringBuilder _startupBuffer = new();
    private bool _isTerminalReady = false;

    // Static cache for quick commands menu by distro/type
    private static readonly Dictionary<string, List<(string DisplayName, List<CommandSnippet> Snippets)>> s_cachedCommandGroups = new();

    // High-performance batching buffer for terminal data
    private readonly StringBuilder _incomingBuffer = new();
    private bool _isDispatchPending = false;
    private readonly object _bufferLock = new();

    // Rolling buffer and state for background network device sniffing & OSC processing
    private readonly StringBuilder _sniffBuffer = new();
    private readonly StringBuilder _oscBuffer = new();
    private readonly object _sniffLock = new();
    private bool _isSniffPending = false;

    // Search: handled inside Terminal.html to avoid WPF Airspace issues with WebView2

    // ─────────────────────────────────────────────────────────────────
    // Embedded window UI elements
    // ─────────────────────────────────────────────────────────────────
    private WindowsFormsHost? _winFormsHost;
    private WinForms.Panel? _containerPanel;
    private RdpShortcutMessageFilter? _rdpMessageFilter;

    // ─────────────────────────────────────────────────────────────────
    // Current Settings State
    // ─────────────────────────────────────────────────────────────────
    private AppSettings? _currentSettings;
    private readonly NexusTerm.Presentation.Core.IEventAggregator? _eventAggregator;

    public SessionHostControl()
    {
        this.Focusable = true;
        this.SetResourceReference(BackgroundProperty, "PrimaryBackgroundBrush");
        this.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
        this.VerticalAlignment = System.Windows.VerticalAlignment.Stretch;
        this.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch;
        this.VerticalContentAlignment = System.Windows.VerticalAlignment.Stretch;

        this.IsVisibleChanged += (s, e) =>
        {
            if (!this.IsVisible)
            {
                Mouse.Capture(null);
                Mouse.OverrideCursor = null;
            }
        };

        this.SizeChanged += OnSessionHostSizeChanged;
        this.Loaded += (s, e) =>
        {
            if (_currentSettings == null)
            {
                var repo = ((App)System.Windows.Application.Current)?.ServiceProvider?.GetService<ISettingsRepository>();
                if (repo != null)
                {
                    _currentSettings = repo.LoadSettings();
                    ApplyTerminalSettings(_currentSettings);
                }
            }
        };

        // Subscribe to global settings updates (e.g. from SettingsWindow)
        _eventAggregator = ((App)System.Windows.Application.Current)?.ServiceProvider?.GetService<NexusTerm.Presentation.Core.IEventAggregator>();
        _eventAggregator?.Subscribe<NexusTerm.Presentation.Core.AppSettingsChangedMessage>(this, msg =>
        {
            Dispatcher.InvokeAsync(() =>
            {
                ApplyTerminalSettings(msg.Settings);
            });
        });

        this.Unloaded += (s, e) =>
        {
            // If control is removed from visual tree and its DataContext is disposed or closing, clean up
            if (DataContext is SessionEntryViewModel sessionVm && sessionVm.IsDisconnected)
            {
                DisposeHost();
            }
        };
    }

    private void OnSessionHostSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _webView?.CoreWebView2?.ExecuteScriptAsync("if(window.resizeTerminal) window.resizeTerminal();");
    }

    /// <summary>Immediately focuses the terminal view (WebView2/Xterm or WinForms host).</summary>
    public void FocusTerminal()
    {
        Dispatcher.InvokeAsync(async () =>
        {
            if (_webView != null)
            {
                if (!_webView.IsKeyboardFocusWithin)
                {
                    _webView.Focus();
                    Keyboard.Focus(_webView);
                }
                if (_webView.CoreWebView2 != null)
                {
                    try
                    {
                        await _webView.CoreWebView2.ExecuteScriptAsync("if (window.term) window.term.focus();");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"FocusTerminal ExecuteScriptAsync failed: {ex.Message}");
                    }
                }
            }
            else if (_winFormsHost != null)
            {
                if (!_winFormsHost.IsKeyboardFocusWithin)
                {
                    _winFormsHost.Focus();
                    Keyboard.Focus(_winFormsHost);
                }
            }
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Opens the in-terminal search bar (Ctrl+F). Search is handled inside Terminal.html.</summary>
    public void ShowSearch()
    {
        _webView?.CoreWebView2?.ExecuteScriptAsync("if (window.showSearch) showSearch();");
    }

    /// <summary>
    /// Updates memory target and activity state when the tab is switched into or out of foreground.
    /// In background, Chromium releases non-essential caches and reduces GPU compositor load.
    /// </summary>
    public void SetTabActiveState(bool isActive)
    {
        try
        {
            if (_webView?.CoreWebView2 != null)
            {
                // CoreWebView2.MemoryUsageTarget is available in recent WebView2 SDKs.
                // Use reflection so it activates if supported by runtime without breaking build if enum differs.
                var prop = _webView.CoreWebView2.GetType().GetProperty("MemoryUsageTarget");
                if (prop != null && prop.CanWrite)
                {
                    // 0 = Normal, 1 = Low
                    var enumType = prop.PropertyType;
                    var targetVal = Enum.ToObject(enumType, isActive ? 0 : 1);
                    prop.SetValue(_webView.CoreWebView2, targetVal);
                }
            }

            if (isActive && _isTerminalReady && _currentSettings != null)
            {
                ApplyTerminalSettings(_currentSettings);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SetTabActiveState Exception: {ex.Message}");
        }
    }

    /// <summary>Exports all text history from the terminal to a text file.</summary>
    public async Task ExportSessionTextAsync()
    {
        if (_webView == null || _webView.CoreWebView2 == null)
        {
            return;
        }

        var vm = DataContext as SessionEntryViewModel;
        string defaultFileName = vm != null
            ? $"{vm.Title}_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
            : $"session_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt";

        // Remove invalid characters from default file name
        foreach (char c in System.IO.Path.GetInvalidFileNameChars())
        {
            defaultFileName = defaultFileName.Replace(c, '_');
        }

        var saveFileDialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Fichiers Texte (*.txt)|*.txt|Tous les fichiers (*.*)|*.*",
            DefaultExt = ".txt",
            FileName = defaultFileName,
            Title = "Exporter l'historique de la session"
        };

        if (saveFileDialog.ShowDialog() == true)
        {
            try
            {
                // Run the script to retrieve terminal text
                string jsonText = await _webView.CoreWebView2.ExecuteScriptAsync("window.getTerminalText ? window.getTerminalText() : ''");

                // Decode the JSON string returned by WebView2
                string text = System.Text.Json.JsonSerializer.Deserialize<string>(jsonText) ?? string.Empty;

                await System.IO.File.WriteAllTextAsync(saveFileDialog.FileName, text, Encoding.UTF8);

                var app = (App)System.Windows.Application.Current;
                var toastService = (IToastService)app.ServiceProvider.GetRequiredService(typeof(IToastService));
                toastService.Success("Historique de session exporté avec succès.");
            }
            catch (Exception ex)
            {
                var app = (App)System.Windows.Application.Current;
                var toastService = (IToastService?)app.ServiceProvider.GetService(typeof(IToastService));
                var exportFailedFmt = System.Windows.Application.Current?.TryFindResource("Session_ExportFailed") as string ?? "Export failed: {0}";
                var errorTitle = System.Windows.Application.Current?.TryFindResource("Common_Error") as string ?? "Error";
                var errorMsg = string.Format(exportFailedFmt, ex.Message);
                if (toastService != null)
                {
                    toastService.Error(errorMsg);
                }
                else
                {
                    System.Windows.MessageBox.Show(errorMsg, errorTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Host Changed Handler
    // ─────────────────────────────────────────────────────────────────

    private static void OnHostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not SessionHostControl control)
        {
            return;
        }

        // Clean up old host
        if (e.OldValue is ISessionHost oldHost)
        {
            oldHost.DataReceived -= control.OnDataReceived;
            oldHost.Detach();
        }

        if (e.NewValue is ISessionHost newHost)
        {
            if (newHost.IsNativeTerminal)
            {
                control.SetupNativeTerminal(newHost);
            }
            else
            {
                control.SetupEmbeddedWindow(newHost);
            }
        }
    }



    private string _lastActivePrompt = string.Empty;

    private void WebView_WebMessageReceived(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (Host == null)
        {
            return;
        }

        try
        {
            string json = e.WebMessageAsJson;
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("type", out var typeProp))
            {
                string? type = typeProp.GetString();
                if (type == "data" && root.TryGetProperty("payload", out var payload))
                {
                    string data = payload.GetString() ?? "";
                    var mainVm = System.Windows.Application.Current?.MainWindow?.DataContext as ViewModels.MainWindowViewModel;
                    if (mainVm != null && mainVm.TabManager.IsBroadcastEnabled)
                    {
                        mainVm.TabManager.BroadcastInput(data);
                    }
                    else
                    {
                        Host.SendInput(data);
                    }
                }
                else if (type == "submit_line" && root.TryGetProperty("payload", out var submitPayload))
                {
                    string? rawLine = submitPayload.GetString();
                    string? command = CommandHistoryHelper.ExtractCommandFromPromptLine(rawLine);
                    if (!string.IsNullOrEmpty(command) &&
                        !CommandHistoryHelper.IsLikelyPasswordPrompt(_lastActivePrompt) &&
                        System.Windows.Application.Current?.MainWindow?.DataContext is ViewModels.MainWindowViewModel mainVm)
                    {
                        string? dist = (DataContext as SessionEntryViewModel)?.RemoteDist ?? mainVm.SelectedSession?.RemoteDist;
                        mainVm.TabManager.RecordTerminalCommand(dist, command);
                    }
                }
                else if (type == "resize")
                {
                    int cols = root.GetProperty("cols").GetInt32();
                    int rows = root.GetProperty("rows").GetInt32();
                    Host.ResizeTerminal(cols, rows, (int)ActualWidth, (int)ActualHeight);
                }
                else if (type == "cwd" && root.TryGetProperty("payload", out var cwdPayload))
                {
                    string rawCwd = cwdPayload.GetString() ?? "";
                    NotifyTerminalDirectoryChanged(rawCwd);
                }
                else if (type == "title" && root.TryGetProperty("payload", out var titlePayload))
                {
                    string rawTitle = titlePayload.GetString() ?? "";
                    ParseTitleForDirectory(rawTitle);
                }
                else if (type == "prompt" && root.TryGetProperty("payload", out var promptPayload))
                {
                    _lastActivePrompt = promptPayload.GetString() ?? "";
                    if (!string.IsNullOrWhiteSpace(_lastActivePrompt))
                    {
                        SniffNetworkDeviceStream(_lastActivePrompt);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"WebView_WebMessageReceived Exception: {ex.Message}");
        }
    }

    private void NotifyTerminalDirectoryChanged(string rawCwd)
    {
        if (string.IsNullOrWhiteSpace(rawCwd))
        {
            return;
        }

        string cleanPath = rawCwd.Trim();
        if (cleanPath.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var uri = new Uri(cleanPath);
                cleanPath = Uri.UnescapeDataString(uri.AbsolutePath);
            }
            catch
            {
                // Fallback to substring if URI parse fails
                int idx = cleanPath.IndexOf('/', 7);
                if (idx >= 0)
                {
                    cleanPath = cleanPath.Substring(idx);
                }
            }
        }

        if (cleanPath.StartsWith("//"))
        {
            int idx = cleanPath.IndexOf('/', 2);
            if (idx >= 0)
            {
                cleanPath = cleanPath.Substring(idx);
            }
        }

        if (string.IsNullOrWhiteSpace(cleanPath))
        {
            return;
        }

        Dispatcher.InvokeAsync(async () =>
        {
            if (DataContext is SessionEntryViewModel sessionVm && sessionVm.SftpBrowser != null)
            {
                if (sessionVm.SftpBrowser.AutoFollowTerminal)
                {
                    await sessionVm.SftpBrowser.NavigateToDirectoryAsync(cleanPath);
                }
            }
        });
    }

    private void ParseTitleForDirectory(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }

        // Try OSC 7 / file:// in title
        int fileIdx = title.IndexOf("file://", StringComparison.OrdinalIgnoreCase);
        if (fileIdx >= 0)
        {
            string urlPart = title.Substring(fileIdx);
            int endIdx = urlPart.IndexOfAny(new[] { ' ', '\t', '\r', '\n', '\a' });
            if (endIdx > 0)
            {
                urlPart = urlPart.Substring(0, endIdx);
            }

            NotifyTerminalDirectoryChanged(urlPart);
            return;
        }

        // Try standard prompt formats: "user@host: /path" or "user@host:/path"
        int colonIdx = title.LastIndexOf(':');
        if (colonIdx >= 0 && colonIdx < title.Length - 1)
        {
            string pathCandidate = title.Substring(colonIdx + 1).Trim();
            if (pathCandidate.StartsWith("/") || pathCandidate.StartsWith("~"))
            {
                NotifyTerminalDirectoryChanged(pathCandidate);
            }
        }
    }

    private async void WebView_NavigationCompleted(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_webView == null)
        {
            return;
        }

        string url = _webView.Source?.ToString() ?? "";
        if (!url.Contains("terminal.local"))
        {
            return;
        }

        var settingsToApply = _currentSettings ?? Settings;
        if (e.IsSuccess && settingsToApply != null)
        {
            // Inject Init
            string fg = NormalizeHexColor(settingsToApply.Ssh.ForegroundColor, "#c9d1d9");
            string bg = NormalizeHexColor(settingsToApply.Ssh.BackgroundColor, "#0d1117");
            string font = settingsToApply.Ssh.FontFamily;
            int size = settingsToApply.Ssh.FontSize;
            int scrollback = settingsToApply.Ssh.Scrollback > 0 ? settingsToApply.Ssh.Scrollback : 20000;

            var ansiColors = new
            {
                green = NormalizeHexColor(settingsToApply.Ssh.AnsiGreen, "#7EE787"),
                blue = NormalizeHexColor(settingsToApply.Ssh.AnsiBlue, "#58A6FF"),
                red = NormalizeHexColor(settingsToApply.Ssh.AnsiRed, "#FF7B72"),
                yellow = NormalizeHexColor(settingsToApply.Ssh.AnsiYellow, "#F2CC60"),
                cyan = NormalizeHexColor(settingsToApply.Ssh.AnsiCyan, "#79C0FF"),
                magenta = NormalizeHexColor(settingsToApply.Ssh.AnsiMagenta, "#BC8CFF")
            };

            static string Js(object? value) =>
                System.Text.Json.JsonSerializer.Serialize(value);

            try
            {
                await _webView.CoreWebView2.ExecuteScriptAsync(
                    $"initTerminal({Js(font)}, {size}, {Js(bg)}, {Js(fg)}, {scrollback}, {Js(ansiColors)});");

                var highlightRulesPayload = (settingsToApply.KeywordHighlightRules ?? new()).Select(r => new
                {
                    isEnabled = r.IsEnabled,
                    name = r.Name,
                    pattern = r.Pattern,
                    colorHex = r.ColorHex,
                    ignoreCase = r.IgnoreCase
                });
                await _webView.CoreWebView2.ExecuteScriptAsync(
                    $"if (window.setHighlightConfig) setHighlightConfig({Js(settingsToApply.EnableKeywordHighlighting)}, {Js(highlightRulesPayload)});");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"WebView_NavigationCompleted ExecuteScriptAsync failed: {ex.Message}");
                return;
            }

            _isTerminalReady = true;
            if (_startupBuffer.Length > 0)
            {
                _webView.CoreWebView2.PostWebMessageAsString(_startupBuffer.ToString());
                _startupBuffer.Clear();
            }

            FocusTerminal();
        }
    }

    private async void SetupNativeTerminal(ISessionHost host)
    {
        try
        {
            _isTerminalReady = false;
            _startupBuffer.Clear();

            // Load Settings from Dependency Property with repository fallback
            _currentSettings = Settings ?? ((App)System.Windows.Application.Current)?.ServiceProvider?.GetService<ISettingsRepository>()?.LoadSettings();

            // Synchronize control background immediately to avoid black flash
            if (_currentSettings != null)
            {
                try
                {
                    string bgHex = NormalizeHexColor(_currentSettings.Ssh.BackgroundColor, "#0d1117");
                    var bgColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(bgHex);
                    this.Background = new SolidColorBrush(bgColor);
                }
                catch { }
            }

            _webView = new WebView2
            {
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
            };

            if (_currentSettings != null)
            {
                try
                {
                    string bgHex = NormalizeHexColor(_currentSettings.Ssh.BackgroundColor, "#0d1117");
                    var bgColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(bgHex);
                    _webView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(bgColor.A, bgColor.R, bgColor.G, bgColor.B);
                }
                catch { }
            }

            this.Content = _webView;

            _webView.WebMessageReceived += WebView_WebMessageReceived;

            // Needs to await core WebView initialization if not already done
            if (_webView.CoreWebView2 == null)
            {
                try
                {
                    var sharedEnv = await GetSharedEnvironmentAsync();
                    await _webView.EnsureCoreWebView2Async(sharedEnv);
                }
                catch
                {
                    string fallbackFolder = NexusTerm.Domain.Common.AppDataPaths.WebView2UserDataDirectory;
                    System.IO.Directory.CreateDirectory(fallbackFolder);
                    var fallbackEnv = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, fallbackFolder);
                    await _webView.EnsureCoreWebView2Async(fallbackEnv);
                }
            }

            if (_webView != null && _webView.CoreWebView2 != null)
            {
                // Map resources to a virtual domain
                string localPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Terminal");
                _webView.CoreWebView2.SetVirtualHostNameToFolderMapping("terminal.local", localPath, Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow);

                var settings = _webView.CoreWebView2.Settings;
                settings.IsGeneralAutofillEnabled = false;
                settings.IsPasswordAutosaveEnabled = false;
                settings.IsStatusBarEnabled = false;
                settings.AreBrowserAcceleratorKeysEnabled = false;

                _webView.CoreWebView2.ContextMenuRequested += WebView_ContextMenuRequested;
                _webView.NavigationCompleted += WebView_NavigationCompleted;

#pragma warning disable S1075 // URI is a virtual host mapped via SetVirtualHostNameToFolderMapping
                // Load cached Terminal HTML directly (V8 bytecode & assets cached in Chromium RAM/disk for instant rendering)
                _webView.CoreWebView2.Navigate("https://terminal.local/Terminal.html");
#pragma warning restore S1075
            }

            // Wire up data received from SSH
            host.DataReceived += OnDataReceived;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SetupNativeTerminal Exception: {ex}");
            var errBlock = new TextBlock
            {
                Text = $"Terminal WebView2 error:\n{ex.Message}",
                Margin = new Thickness(16),
                TextWrapping = TextWrapping.Wrap
            };
            errBlock.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            Content = errBlock;
        }
    }


    private void OnDataReceived(string data)
    {
        // 1. Buffer data for UI dispatch (posting to WebView2 / xterm)
        lock (_bufferLock)
        {
            _incomingBuffer.Append(data);
            if (!_isDispatchPending)
            {
                _isDispatchPending = true;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, DispatchTerminalData);
            }
        }

        // 2. Offload prompt sniffing and OSC parsing entirely to background thread pool
        // to prevent UI stalls or regex execution during high-volume terminal output
        lock (_sniffLock)
        {
            _sniffBuffer.Append(data);
            if (_sniffBuffer.Length > 4096)
            {
                _sniffBuffer.Remove(0, _sniffBuffer.Length - 4096);
            }

            _oscBuffer.Append(data);
            if (_oscBuffer.Length > 8192)
            {
                _oscBuffer.Remove(0, _oscBuffer.Length - 8192);
            }

            if (!_isSniffPending)
            {
                _isSniffPending = true;
                _ = Task.Run(ProcessBackgroundSniffAndOscAsync);
            }
        }
    }

    private void DispatchTerminalData()
    {
        string combinedData;
        lock (_bufferLock)
        {
            combinedData = _incomingBuffer.ToString();
            _incomingBuffer.Clear();
            _isDispatchPending = false;
        }

        if (!_isTerminalReady)
        {
            _startupBuffer.Append(combinedData);
            return;
        }

        if (_webView != null && _webView.CoreWebView2 != null && combinedData.Length > 0)
        {
            try
            {
                _webView.CoreWebView2.PostWebMessageAsString(combinedData);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"PostWebMessageAsString Exception: {ex.Message}");
            }
        }
    }

    private async Task ProcessBackgroundSniffAndOscAsync()
    {
        try
        {
            string sniffData;
            string oscData;
            bool hasCarryOver;
            lock (_sniffLock)
            {
                sniffData = _sniffBuffer.ToString();
                oscData = _oscBuffer.ToString();
                _oscBuffer.Clear();
                hasCarryOver = _oscCarryOver.Length > 0;
                _isSniffPending = false;
            }

            if (string.IsNullOrEmpty(sniffData) && string.IsNullOrEmpty(oscData))
            {
                return;
            }

            // Background sniffing of network devices (regex heavy)
            if (!string.IsNullOrEmpty(sniffData))
            {
                SniffNetworkDeviceStream(sniffData);
            }

            // Background extraction of OSC sequences (OSC 7 for CWD, OSC 0/2 for title)
            // Only scan newly arrived bytes (plus any incomplete carry-over), never the rolling sniff buffer.
            if (!string.IsNullOrEmpty(oscData) &&
                (hasCarryOver || oscData.Contains("\x1b]7;") || oscData.Contains("\x1b]0;") || oscData.Contains("\x1b]2;")))
            {
                ExtractOscFromRawData(oscData);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ProcessBackgroundSniff Exception: {ex.Message}");
        }
        await Task.CompletedTask;
    }

    // Regex to strip ANSI sequences (CSI escape codes, basic escapes, and OSC title sequences)
    private static readonly System.Text.RegularExpressions.Regex AnsiRegex = new(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07]*\x07|\][^\x1B]*\x1B\\|[@-Z\\-_])", System.Text.RegularExpressions.RegexOptions.Compiled);

    private void SniffNetworkDeviceStream(string text)
    {
        try
        {
            var sessionVm = Dispatcher.Invoke(() => DataContext as SessionEntryViewModel);
            if (sessionVm is null)
            {
                return;
            }

            // Only skip if we have a high-confidence detection already.
            bool alreadyDetectedReliably = sessionVm.IsNetworkDevice ||
                (!string.IsNullOrEmpty(sessionVm.RemoteDist) &&
                 sessionVm.RemoteDist != "Inconnu" &&
                 sessionVm.RemoteDist != "Système distant" &&
                 sessionVm.RemoteDist != "Linux");  // Linux from stream alone is not reliable
            if (alreadyDetectedReliably)
            {
                return;
            }

            string clean = AnsiRegex.Replace(text, "");
            // Strip any remaining control characters (except newline/CR/tab)
            clean = System.Text.RegularExpressions.Regex.Replace(clean, @"[\x00-\x08\x0B\x0C\x0E-\x1F]+", "");
            if (string.IsNullOrWhiteSpace(clean))
            {
                return;
            }

            var detected = NexusTerm.Application.Services.NetworkDeviceDetector.SniffFromStream(clean, Host?.ServerVersion);
            if (detected != null)
            {
                string infoStr = detected.ToDelimitedString();
                Dispatcher.BeginInvoke(() =>
                {
                    sessionVm.RemoteOsInfo = infoStr;
                });
            }
        }
        catch
        {
        }
    }

    private const int MaxOscCarryOverLength = 2048;
    private string _oscCarryOver = string.Empty;

    private void ExtractOscFromRawData(string text)
    {
        try
        {
            string data;
            lock (_sniffLock)
            {
                data = _oscCarryOver.Length > 0 ? _oscCarryOver + text : text;
                _oscCarryOver = string.Empty;
            }

            string pendingCarryOver = string.Empty;

            // OSC 7: ESC ] 7 ; url ST or BEL
            int osc7Idx = data.IndexOf("\x1b]7;");
            while (osc7Idx >= 0)
            {
                int start = osc7Idx + 4;
                int end = data.IndexOfAny(new[] { '\a', '\x1b' }, start);
                if (end < 0)
                {
                    if (data.Length - osc7Idx <= MaxOscCarryOverLength)
                    {
                        pendingCarryOver = data.Substring(osc7Idx);
                    }
                    break;
                }
                if (end > start)
                {
                    string oscUrl = data.Substring(start, end - start);
                    NotifyTerminalDirectoryChanged(oscUrl);
                }
                osc7Idx = data.IndexOf("\x1b]7;", end);
            }

            // OSC 0 / 2: title changes
            int oscTitleIdx = data.IndexOf("\x1b]0;");
            int osc2Idx = data.IndexOf("\x1b]2;");
            if (oscTitleIdx < 0 || (osc2Idx >= 0 && osc2Idx < oscTitleIdx))
            {
                oscTitleIdx = osc2Idx;
            }
            while (oscTitleIdx >= 0)
            {
                int start = oscTitleIdx + 4;
                int end = data.IndexOfAny(new[] { '\a', '\x1b' }, start);
                if (end < 0)
                {
                    if (pendingCarryOver.Length == 0 && data.Length - oscTitleIdx <= MaxOscCarryOverLength)
                    {
                        pendingCarryOver = data.Substring(oscTitleIdx);
                    }
                    break;
                }
                if (end > start)
                {
                    string title = data.Substring(start, end - start);
                    ParseTitleForDirectory(title);
                }
                int next0 = data.IndexOf("\x1b]0;", end);
                int next2 = data.IndexOf("\x1b]2;", end);
                if (next0 >= 0 && next2 >= 0)
                {
                    oscTitleIdx = Math.Min(next0, next2);
                }
                else if (next0 >= 0)
                {
                    oscTitleIdx = next0;
                }
                else
                {
                    oscTitleIdx = next2;
                }
            }

            if (pendingCarryOver.Length > 0)
            {
                lock (_sniffLock)
                {
                    _oscCarryOver = pendingCarryOver;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ExtractOscFromRawData Exception: {ex.Message}");
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Cleanup
    // ─────────────────────────────────────────────────────────────────

    public void DisposeHost()
    {
        _eventAggregator?.Unsubscribe<NexusTerm.Presentation.Core.AppSettingsChangedMessage>(this);
        if (_rdpMessageFilter != null)
        {
            try
            {
                WinForms.Application.RemoveMessageFilter(_rdpMessageFilter);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RemoveMessageFilter Exception: {ex.Message}");
            }
            _rdpMessageFilter = null;
        }

        if (Host != null)
        {
            Host.DataReceived -= OnDataReceived;
            Host.Detach();
        }

        if (_webView != null)
        {
            this.Content = null;
            var webViewToRelease = _webView;
            _webView = null;

            try
            {
                webViewToRelease.WebMessageReceived -= WebView_WebMessageReceived;
                webViewToRelease.NavigationCompleted -= WebView_NavigationCompleted;
                if (webViewToRelease.CoreWebView2 != null)
                {
                    webViewToRelease.CoreWebView2.ContextMenuRequested -= WebView_ContextMenuRequested;
                    // Navigate to about:blank to clear the terminal state
                    webViewToRelease.CoreWebView2.Navigate("about:blank");
                }

                webViewToRelease.Dispose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"DisposeHost WebView release Exception: {ex.Message}");
                try { webViewToRelease.Dispose(); }
                catch (Exception dispEx)
                {
                    System.Diagnostics.Debug.WriteLine($"DisposeHost nested WebView Dispose Exception: {dispEx.Message}");
                }
            }
        }

        _containerPanel?.Dispose();
        _winFormsHost?.Dispose();
    }


    // ─────────────────────────────────────────────────────────────────
    // Shared CoreWebView2Environment to optimize memory (RAM) usage & startup
    // ─────────────────────────────────────────────────────────────────
    private static Task<Microsoft.Web.WebView2.Core.CoreWebView2Environment>? _environmentTask;
    private static readonly object _envLock = new();

    /// <summary>
    /// Pre-warms the shared WebView2 Chromium environment in the background
    /// so subsequent SSH session tab openings render instantaneously.
    /// </summary>
    public static void PrewarmEnvironment()
    {
        _ = GetSharedEnvironmentAsync();
    }

    private static Task<Microsoft.Web.WebView2.Core.CoreWebView2Environment> GetSharedEnvironmentAsync()
    {
        lock (_envLock)
        {
            if (_environmentTask == null)
            {
                _environmentTask = Task.Run(async () =>
                {
                    string userDataFolder = NexusTerm.Domain.Common.AppDataPaths.WebView2UserDataDirectory;
                    System.IO.Directory.CreateDirectory(userDataFolder);

                    var options = new Microsoft.Web.WebView2.Core.CoreWebView2EnvironmentOptions
                    {
                        // Strip unused Chromium background bloat to reduce startup time, CPU and RAM footprint per tab
                        AdditionalBrowserArguments = "--disable-features=Translate,OptimizationHints,MediaRouter,DialMediaRouteProvider "
                            + "--disable-speech-api --disable-background-networking --disable-component-update "
                            + "--disable-sync --disable-domain-reliability --disable-extensions "
                            + "--disable-gpu"
                    };

                    return await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(
                        browserExecutableFolder: null,
                        userDataFolder: userDataFolder,
                        options: options
                    );
                });
            }
            return _environmentTask;
        }
    }
}
