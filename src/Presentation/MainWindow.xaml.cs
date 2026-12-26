using System.Windows;
using System.Windows.Controls;
using NexusTerm.Presentation.ViewModels;
using NexusTerm.Presentation.Views;
using NexusTerm.Presentation.Controls;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation;

/// <summary>
/// MainWindow code-behind. Wires ViewModel events to dialog display.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly IEventAggregator _eventAggregator;

    /// <param name="viewModel">The root view model.</param>
    /// <param name="eventAggregator">The event aggregator.</param>
    public MainWindow(MainWindowViewModel viewModel, IEventAggregator eventAggregator)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));

        InitializeComponent();
        
        DataContext = _viewModel;
        
        // Subscribe to dialog requests via EventAggregator
        _eventAggregator.Subscribe<ShowCredentialManagerMessage>(this, msg => ShowCredentialManagerWindow(msg.ViewModel));
        _eventAggregator.Subscribe<ShowNewSessionMessage>(this, msg => ShowNewSessionDialog(msg.ViewModel));
        _eventAggregator.Subscribe<ShowEditSessionMessage>(this, msg => ShowEditSessionDialog(msg.ViewModel));
        _eventAggregator.Subscribe<ShowSettingsMessage>(this, msg => ShowSettingsWindow(msg.ViewModel));
        _eventAggregator.Subscribe<ShowCommandLibraryMessage>(this, msg => ShowCommandLibraryWindow(msg.ViewModel));
        _eventAggregator.Subscribe<ShowAboutMessage>(this, msg => ShowAboutWindow());
        _eventAggregator.Subscribe<ShowIconManagerMessage>(this, _ => ShowIconManagerDialog());
        _eventAggregator.Subscribe<ShowSftpPropertiesMessage>(this, msg => ShowSftpPropertiesDialog(msg.Details));
        
        _viewModel.SearchRequested += HandleSearchRequested;
        _viewModel.ExportRequested += HandleExportRequested;
        
        // Inactivity monitoring and input shortcuts
        this.PreviewMouseMove += (s, e) =>
        {
            ResetInactivity();
            if (_viewModel.SelectedSession?.IsDisconnected == true)
            {
                if (System.Windows.Input.Mouse.OverrideCursor != null)
                {
                    System.Windows.Input.Mouse.OverrideCursor = null;
                }
            }
        };

        this.PreviewKeyDown += (s, e) =>
        {
            ResetInactivity();
        };
        StartInactivityTimer();
        Loaded += async (s, e) => await CheckForStartupUpdateAsync();
    }

    private Services.UpdateInfo? _startupUpdateInfo;

    private async Task CheckForStartupUpdateAsync()
    {
        try
        {
            var settingsRepo = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetService<NexusTerm.Application.Interfaces.ISettingsRepository>(((App)System.Windows.Application.Current).ServiceProvider);
            var settings = settingsRepo?.LoadSettings();
            if (settings != null && !settings.CheckForUpdatesOnStartup)
                return;

            var update = await Services.UpdateService.CheckForUpdateAsync();
            if (update is null)
                return;

            _startupUpdateInfo = update;
            UpdateBannerText.Text = $"Mise à jour {Services.UpdateService.FormatVersion(update.LatestVersion)} disponible";
            UpdateBanner.Visibility = Visibility.Visible;
        }
        catch
        {
            // Silent on startup if offline or GitHub unreachable
        }
    }

    private async void UpdateBannerInstallBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_startupUpdateInfo is null)
            return;

        UpdateBannerInstallBtn.Visibility = Visibility.Collapsed;
        UpdateBannerText.Text = $"Téléchargement de la version {Services.UpdateService.FormatVersion(_startupUpdateInfo.LatestVersion)}...";
        UpdateBannerProgress.Value = 0;
        UpdateBannerProgress.Visibility = Visibility.Visible;
        UpdateBannerProgressText.Visibility = Visibility.Visible;

        var progress = new Progress<(long BytesRead, long? TotalBytes)>(p =>
        {
            var (percent, isIndeterminate, label) = Services.UpdateService.FormatProgress(p.BytesRead, p.TotalBytes);
            UpdateBannerProgress.IsIndeterminate = isIndeterminate;
            UpdateBannerProgress.Value = percent;
            UpdateBannerProgressText.Text = label;
        });

        try
        {
            await Services.UpdateService.DownloadAndInstallAsync(_startupUpdateInfo.DownloadUrl, progress);
        }
        catch (Exception ex)
        {
            UpdateBannerText.Text = $"Échec : {ex.Message}";
            UpdateBannerInstallBtn.Visibility = Visibility.Visible;
            UpdateBannerProgress.Visibility = Visibility.Collapsed;
            UpdateBannerProgressText.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateBannerCloseBtn_Click(object sender, RoutedEventArgs e)
    {
        UpdateBanner.Visibility = Visibility.Collapsed;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyMicaEffect();

        // Listen for thread-level Win32 messages so keystrokes work even if WebView2 or WinForms hosts retain focus
        System.Windows.Interop.ComponentDispatcher.ThreadPreprocessMessage += OnThreadPreprocessMessage;
    }

    protected override void OnClosed(EventArgs e)
    {
        System.Windows.Interop.ComponentDispatcher.ThreadPreprocessMessage -= OnThreadPreprocessMessage;
        base.OnClosed(e);
    }

    private void OnThreadPreprocessMessage(ref System.Windows.Interop.MSG msg, ref bool handled)
    {
        if (!IsActive) return;

        // WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104
        if (msg.message != 0x0100 && msg.message != 0x0104)
        {
            return;
        }

        var selectedSession = _viewModel.SelectedSession;
        if (selectedSession == null || !selectedSession.IsDisconnected)
        {
            return;
        }

        // Do not intercept if user is typing in a text box
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)
        {
            return;
        }

        // Check configured shortcuts for disconnected session actions
        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        int vk = (int)msg.wParam;

        var shortcuts = GetConfiguredShortcuts();
        string reconnectShortcut = shortcuts.TryGetValue("Session.Reconnect", out var rs) ? rs : "R";
        string closeShortcut = shortcuts.TryGetValue("Session.CloseDisconnected", out var cs) ? cs : "F";

        if (Services.ShortcutHelper.MatchesVirtualKey(reconnectShortcut, vk, modifiers))
        {
            if (selectedSession.ReconnectCommand.CanExecute(null))
            {
                handled = true;
                selectedSession.ReconnectCommand.Execute(null);
            }
        }
        else if (Services.ShortcutHelper.MatchesVirtualKey(closeShortcut, vk, modifiers))
        {
            if (selectedSession.CloseCommand.CanExecute(null))
            {
                handled = true;
                selectedSession.CloseCommand.Execute(null);
            }
        }
    }

    private static IReadOnlyDictionary<string, string> GetConfiguredShortcuts()
    {
        try
        {
            if (System.Windows.Application.Current is App app)
            {
                var settingsRepo = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                    .GetService<NexusTerm.Application.Interfaces.ISettingsRepository>(app.ServiceProvider);
                var shortcuts = settingsRepo?.LoadSettings().KeyboardShortcuts;
                if (shortcuts != null && shortcuts.Count > 0)
                {
                    return shortcuts;
                }
            }
        }
        catch
        {
            // Fall back to defaults
        }

        return NexusTerm.Domain.Models.AppSettings.GetDefaultKeyboardShortcuts();
    }

    private void ApplyMicaEffect()
    {
        if (Environment.OSVersion.Version.Build >= 22000) // Windows 11
        {
            var windowInteropHelper = new WindowInteropHelper(this);
            IntPtr hwnd = windowInteropHelper.Handle;
            
            // DWMWA_SYSTEMBACKDROP_TYPE = 38
            // 2 = Mica
            int backdropType = 2;
            DwmSetWindowAttribute(hwnd, 38, ref backdropType, sizeof(int));
            
            // Dark mode support for title bar
            int darkMode = 1;
            DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private void HandleSearchRequested(SessionEntryViewModel vm)
    {
        // Find the specific SessionHostControl whose DataContext matches the session VM
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            var hostControl = FindVisualChild<SessionHostControl>(this, c => c.DataContext == vm);
            if (hostControl != null)
            {
                hostControl.ShowSearch();
            }
        });
    }

    private void HandleExportRequested(SessionEntryViewModel vm)
    {
        // Find the specific SessionHostControl whose DataContext matches the session VM
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, async () =>
        {
            var hostControl = FindVisualChild<SessionHostControl>(this, c => c.DataContext == vm);
            if (hostControl != null)
            {
                await hostControl.ExportSessionTextAsync();
            }
        });
    }

    private T? FindVisualChild<T>(DependencyObject obj, Func<T, bool>? predicate = null) where T : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(obj); i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(obj, i);
            if (child is T t && (predicate == null || predicate(t)))
                return t;
            
            T? childOfChild = FindVisualChild<T>(child, predicate);
            if (childOfChild != null)
                return childOfChild;
        }
        return null;
    }

    private void ShowAboutWindow()
    {
        var window = new AboutWindow()
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void ShowIconManagerDialog()
    {
        var app = System.Windows.Application.Current as App;
        if (app == null) return;

        var vmFactory = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Func<IconPickerViewModel>>(app.ServiceProvider);
        if (vmFactory == null) return;

        var pickerVm = vmFactory();
        var dialog = new IconPickerView(pickerVm)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void ShowSettingsWindow(SettingsViewModel vm)
    {
        var window = new SettingsWindow(vm, _eventAggregator)
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void ShowCommandLibraryWindow(CommandLibraryViewModel vm)
    {
        var window = new CommandLibraryWindow(vm)
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void ShowCredentialManagerWindow(CredentialManagerViewModel vm)
    {
        var window = new CredentialManagerWindow(vm, _eventAggregator)
        {
            Owner = this
        };
        window.Show();
    }

    private void ShowNewSessionDialog(NewSessionViewModel vm)
    {
        // Wire connect handler directly to ConnectionViewModel
        vm.ConnectRequested += _viewModel.Connection.HandleNewSessionConnectAsync;
        vm.SaveOnlyRequested += _viewModel.Connection.HandleNewSessionSaveOnlyAsync;

        var dialog = new NewSessionDialog(vm, _eventAggregator)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void ShowEditSessionDialog(NewSessionViewModel vm)
    {
        var dialog = new NewSessionDialog(vm, _eventAggregator)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void ShowSftpPropertiesDialog(NexusTerm.Application.DTOs.FileDetailsDto details)
    {
        var propWindow = new Views.SftpPropertiesWindow(details)
        {
            Owner = this
        };
        propWindow.ShowDialog();
    }



    // ─────────────────────────────────────────────────────────────────
    // Top Bar Handlers
    // ─────────────────────────────────────────────────────────────────
    private void OutilsButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button button && button.ContextMenu != null)
        {
            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            button.ContextMenu.IsOpen = true;
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Inactivity Monitoring (Point 24)
    // ─────────────────────────────────────────────────────────────────
    private System.Windows.Threading.DispatcherTimer? _inactivityTimer;
    private DateTime _lastActivityTime = DateTime.UtcNow;

    private void StartInactivityTimer()
    {
        _inactivityTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _inactivityTimer.Tick += InactivityTimer_Tick;
        _inactivityTimer.Start();
    }

    private void ResetInactivity()
    {
        _lastActivityTime = DateTime.UtcNow;
    }

    private void InactivityTimer_Tick(object? sender, EventArgs e)
    {
        var settings = _viewModel.Settings;
        if (settings == null) return;

        int timeoutMinutes = settings.InactivityTimeout;
        if (timeoutMinutes <= 0) return;

        if ((DateTime.UtcNow - _lastActivityTime).TotalMinutes >= timeoutMinutes)
        {
            ResetInactivity();

            var activeSessions = _viewModel.Sessions
                .Where(s => s.Protocol != Domain.Enums.ProtocolType.None && !s.IsDisconnected)
                .ToList();

            if (activeSessions.Count > 0)
            {
                foreach (var session in activeSessions)
                {
                    session.IsDisconnected = true;
                    session.ErrorMessage = "Déconnecté automatiquement pour inactivité.";
                    session.DetachHost();
                }
                _viewModel.ToastService.Warning("Toutes les sessions ont été déconnectées pour inactivité.", "Inactivité");
            }
        }
    }

}
