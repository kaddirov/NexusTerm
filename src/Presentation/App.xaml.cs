using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using NexusTerm.Infrastructure;
using NexusTerm.Infrastructure.Logging;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.ViewModels;
using NexusTerm.Presentation.Services;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation;

/// <summary>
/// Application entry point. Configures DI container and creates the main window.
/// </summary>
public partial class App : System.Windows.Application
{
    private System.Threading.Mutex? _mutex;
    private const string MutexName = "Local\\NexusTerm-SingleInstance-Mutex-2a9fbc7a";

    public IServiceProvider ServiceProvider => _serviceProvider ?? throw new InvalidOperationException("ServiceProvider not initialized.");
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Configure Serilog structured logging at the very beginning
        try
        {
            string logDir = NexusTerm.Domain.Common.AppDataPaths.LogsDirectory;
            System.IO.Directory.CreateDirectory(logDir);
            string logPath = System.IO.Path.Combine(logDir, "log-.txt");

            Serilog.Log.Logger = new Serilog.LoggerConfiguration()
#if DEBUG
                .MinimumLevel.Debug()
#else
                .MinimumLevel.Information()
#endif
                .WriteTo.File(
                    logPath,
                    rollingInterval: Serilog.RollingInterval.Day,
                    retainedFileCountLimit: 14,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
                .CreateLogger();

            Serilog.Log.Information("NexusTerm process {PID} starting up (Portable={IsPortable})...",
                Environment.ProcessId, NexusTerm.Domain.Common.AppDataPaths.IsPortableMode);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to initialize Serilog: {ex.Message}");
        }

        _mutex = new System.Threading.Mutex(true, MutexName, out bool createdNew);

        if (!createdNew)
        {
            Serilog.Log.Warning("Single-instance check failed (createdNew=false). Focusing existing instance and shutting down process {PID}.", Environment.ProcessId);
            // Focus the existing instance and shut down
            FocusExistingInstance();
            Shutdown();
            return;
        }

        // Enable Multi-Core JIT for ultra-fast startup times
        try
        {
            string cachePath = NexusTerm.Domain.Common.AppDataPaths.JitProfilesDirectory;
            System.IO.Directory.CreateDirectory(cachePath);
            System.Runtime.ProfileOptimization.SetProfileRoot(cachePath);
            System.Runtime.ProfileOptimization.StartProfile("Startup.profile");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ProfileOptimization startup failed: {ex.Message}");
        }

        // Hook global exception handlers immediately
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        DispatcherUnhandledException += App_DispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

        base.OnStartup(e);

        try
        {
            // Configure DI container
            var services = new ServiceCollection();
            ConfigureServices(services);
            _serviceProvider = services.BuildServiceProvider();

            // Apply theme & language before showing UI
            var settingsRepo = _serviceProvider.GetRequiredService<NexusTerm.Application.Interfaces.ISettingsRepository>();
            var settings = settingsRepo.LoadSettings();
            NexusTerm.Presentation.Services.ThemeManager.ApplyTheme(settings.Theme);
            NexusTerm.Presentation.Services.LocalizationManager.ApplyLanguage(settings.Language);

            // Pre-warm the shared WebView2 Chromium environment in background for zero-latency terminal tab creation
            NexusTerm.Presentation.Controls.SessionHostControl.PrewarmEnvironment();

            // Create and show main window
            var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            mainWindow.Show();

            // If launched by double-clicking a .ntbx backup file, open the import dialog pre-filled.
            var ntbxPath = Array.Find(e.Args, arg =>
                arg.EndsWith(".ntbx", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(arg));
            if (!string.IsNullOrEmpty(ntbxPath))
            {
                _ = mainWindow.Dispatcher.InvokeAsync(async () => await HandleBackupFileLaunchAsync(mainWindow, ntbxPath));
            }
        }
        catch (Exception ex)
        {
            HandleCriticalStartupError(ex);
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // ─── Structured Logging ───
        services.AddLogging(loggingBuilder =>
        {
            loggingBuilder.AddSerilog(dispose: true);
        });

        // ─── Backend & Infrastructure Core ───
        services.AddInfrastructureServices();
        services.AddSingleton<Func<NexusTerm.Domain.Models.Session, string, System.Security.SecureString, TimeSpan, NexusTerm.Domain.Models.AppSettings, ISessionHost>>(
            sp => (session, username, password, timeout, appSettings) =>
            {
                var rdp = new RdpHost(sp.GetRequiredService<ICrashLogger>(), appSettings);
                rdp.Start(session, username, password, timeout);
                return rdp;
            });

        // ─── Presentation Specific Services ───
        services.AddSingleton<NexusTerm.Application.Interfaces.IDialogService, NexusTerm.Presentation.Services.WpfDialogService>();
        services.AddSingleton<NexusTerm.Application.Interfaces.ILocalizationService, NexusTerm.Presentation.Services.LocalizationService>();
        services.AddSingleton<NexusTerm.Application.Interfaces.IHostKeyUiService, NexusTerm.Presentation.Services.WpfHostKeyUiService>();
        services.AddSingleton<IToastService, ToastService>();
        services.AddSingleton<IEventAggregator, EventAggregator>();
        services.AddSingleton<NexusTerm.Presentation.Services.TreePersistenceService>();
        services.AddSingleton<NexusTerm.Presentation.Services.TreeOperationsService>();

        // ─── View Models ───
        services.AddTransient<AddCredentialViewModel>();
        services.AddTransient<Func<AddCredentialViewModel>>(sp => () => sp.GetRequiredService<AddCredentialViewModel>());
        services.AddTransient<IconPickerViewModel>();
        services.AddTransient<Func<IconPickerViewModel>>(sp => () => sp.GetRequiredService<IconPickerViewModel>());
        services.AddTransient<NewSessionViewModel>();
        services.AddTransient<Func<NewSessionViewModel>>(sp => () => sp.GetRequiredService<NewSessionViewModel>());

        services.AddTransient<Func<NexusTerm.Application.Interfaces.ISftpService, SftpBrowserViewModel>>(
            sp => sftpService => new SftpBrowserViewModel(
                sftpService,
                sp.GetRequiredService<NexusTerm.Application.Interfaces.IDialogService>(),
                sp.GetRequiredService<NexusTerm.Presentation.Core.IEventAggregator>()));

        services.AddSingleton<CredentialManagerViewModel>();
        services.AddTransient<Func<CredentialManagerViewModel>>(sp => () => sp.GetRequiredService<CredentialManagerViewModel>());
        services.AddSingleton<SidebarViewModel>();
        services.AddSingleton<CommandPaletteViewModel>();
        services.AddSingleton<NexusTerm.Application.Interfaces.ICommandHistoryRepository, NexusTerm.Infrastructure.Persistence.JsonCommandHistoryRepository>();
        services.AddSingleton<TabManagerViewModel>();
        services.AddSingleton<ConnectionViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<Func<SettingsViewModel>>(sp => () => sp.GetRequiredService<SettingsViewModel>());
        services.AddTransient<CommandLibraryViewModel>();
        services.AddTransient<Func<CommandLibraryViewModel>>(sp => () => sp.GetRequiredService<CommandLibraryViewModel>());

        // ─── Windows ───
        services.AddSingleton<MainWindow>();
        services.AddTransient<NexusTerm.Presentation.Views.SettingsWindow>();
    }

    // ─── Global Exception Handlers ───

    private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        LogCrash(e.Exception, "WPF Dispatcher");
        e.Handled = true; // Prevent immediate crash if possible, but we'll shutdown gracefully
        Shutdown(1);
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogCrash(ex, "AppDomain Unhandled");
        }
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        try
        {
            var logger = _serviceProvider?.GetService<NexusTerm.Application.Interfaces.ICrashLogger>()
                          ?? new NexusTerm.Infrastructure.Logging.CrashLogger();
            logger.LogCrash(e.Exception, "Unobserved Task");
        }
        catch (Exception logEx)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to log unobserved task exception: {logEx.Message}");
        }
        e.SetObserved(); // Prevent process termination
    }

    private async Task HandleBackupFileLaunchAsync(MainWindow owner, string ntbxPath)
    {
        if (_serviceProvider == null)
        {
            return;
        }

        var dialogService = _serviceProvider.GetRequiredService<NexusTerm.Application.Interfaces.IDialogService>();
        var backupService = _serviceProvider.GetRequiredService<NexusTerm.Application.Interfaces.IConfigurationBackupService>();
        var loc = _serviceProvider.GetRequiredService<NexusTerm.Application.Interfaces.ILocalizationService>();
        var toast = _serviceProvider.GetRequiredService<IToastService>();

        var vm = new BackupDialogViewModel(isExport: false, dialogService: dialogService) { FilePath = ntbxPath };
        var dialog = new Views.BackupDialogWindow(vm) { Owner = owner };
        dialog.ShowDialog();

        if (!vm.DialogResult)
        {
            return;
        }

        var title = loc.GetString("Common_Warning", "Attention");
        var message = loc.GetString("Msg_ImportOverwriteConfirm", "L'importation va écraser votre configuration actuelle (Sessions, Identifiants, Paramètres).\n\nSouhaitez-vous continuer ?");
        if (!await dialogService.ShowConfirmationAsync(title, message))
        {
            return;
        }

        try
        {
            await backupService.ImportAsync(vm.FilePath, vm.Password);
            toast.Success(loc.GetString("Msg_ConfigImportSuccess", "Configuration importée ! Redémarrage..."));
            await Task.Delay(1000);
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exePath) { UseShellExecute = true });
            }
            Shutdown();
        }
        catch (Exception ex)
        {
            toast.Error(loc.Format("Msg_ConfigImportFailed", ex.Message));
        }
    }

    private void LogCrash(Exception ex, string context)
    {
        try
        {
            var logger = _serviceProvider?.GetService<NexusTerm.Application.Interfaces.ICrashLogger>()
                          ?? new NexusTerm.Infrastructure.Logging.CrashLogger(); // Fallback if DI failed

            // Synchronous call to avoid deadlocks in crash handler
            var logPath = logger.LogCrash(ex, context);

            if (Current != null && Current.Dispatcher != null)
            {
                if (Current.Dispatcher.CheckAccess())
                {
                    ShowCrashDialog(ex, logPath);
                }
                else
                {
                    try
                    {
                        Current.Dispatcher.Invoke(() => ShowCrashDialog(ex, logPath));
                    }
                    catch
                    {
                        System.Windows.MessageBox.Show(
                            $"A critical error occurred and the application must close.\n\nError: {ex.Message}\n\nCrash log saved to:\n{logPath}",
                            "NexusTerm Crash Report",
                            System.Windows.MessageBoxButton.OK,
                            System.Windows.MessageBoxImage.Error);
                    }
                }
            }
            else
            {
                System.Windows.MessageBox.Show(
                    $"A critical error occurred and the application must close.\n\nError: {ex.Message}\n\nCrash log saved to:\n{logPath}",
                    "NexusTerm Crash Report",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
            }
        }
        catch (Exception logEx)
        {
            try
            {
                System.Windows.MessageBox.Show(
                    $"CRITICAL ERROR: Failed to log crash.\n\nOriginal: {ex.Message}\nLogging Error: {logEx.Message}",
                    "NexusTerm Fatal Error",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
            }
            catch
            {
                System.Diagnostics.Debug.WriteLine($"CRITICAL ERROR: {ex.Message}");
            }
        }
    }

    private void ShowCrashDialog(Exception ex, string? logPath)
    {
        string message = $"A critical error occurred and the application must close.\n\nError: {ex.Message}\n\n";
        if (logPath != null)
        {
            message += $"Crash log saved to:\n{logPath}";
        }


        NexusTerm.Presentation.Views.CustomMessageBox.Show(message, "NexusTerm Crash Report", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
    }

    private void HandleCriticalStartupError(Exception ex)
    {
        var inner = ex;
        while (inner != null)
        {
            Console.WriteLine("Startup Error: " + inner.Message);
            inner = inner.InnerException;
        }

        // Try to log via fallback logger
        new NexusTerm.Infrastructure.Logging.CrashLogger().LogCrash(ex, "Startup");


        NexusTerm.Presentation.Views.CustomMessageBox.Show($"Critical Startup Error: {ex.Message}", "NexusTerm Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        Shutdown(1);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;

    private static void FocusExistingInstance()
    {
        try
        {
            var currentProcess = System.Diagnostics.Process.GetCurrentProcess();
            foreach (var process in System.Diagnostics.Process.GetProcessesByName(currentProcess.ProcessName))
            {
                if (process.Id != currentProcess.Id)
                {
                    IntPtr hWnd = process.MainWindowHandle;
                    if (hWnd != IntPtr.Zero)
                    {
                        ShowWindow(hWnd, SW_RESTORE);
                        SetForegroundWindow(hWnd);
                    }
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to focus existing instance: {ex.Message}");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_mutex != null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ObjectDisposedException) { }
            catch (ApplicationException) { }
            _mutex.Dispose();
            _mutex = null;
        }

        _serviceProvider?.Dispose();
        Serilog.Log.CloseAndFlush();
        base.OnExit(e);
    }
}
