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

public sealed partial class SessionHostControl
{
    // ─────────────────────────────────────────────────────────────────
    // Embedded Window Setup (RDP, etc.)
    // ─────────────────────────────────────────────────────────────────

    private void SetupEmbeddedWindow(ISessionHost host)
    {
        // If the host provides a WinForms control directly (e.g., RDP ActiveX),
        // set it as WindowsFormsHost.Child for proper ActiveX siting.
        if (host.EmbeddedControl is WinForms.Control embeddedControl)
        {
            _winFormsHost = new WindowsFormsHost
            {
                Child = embeddedControl,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
            };

            // Register message filter to intercept global WPF shortcuts (Ctrl+P, Ctrl+T, Ctrl+W, Ctrl+Tab)
            // when the RDP ActiveX control holds Win32 focus.
            if (_rdpMessageFilter == null)
            {
                _rdpMessageFilter = new RdpShortcutMessageFilter();
                WinForms.Application.AddMessageFilter(_rdpMessageFilter);
            }

            this.Content = _winFormsHost;

            // Wait until both WPF layout AND WinForms handle are ready,
            // then resize to fill the container and start the RDP connection.
            _winFormsHost.Loaded += (s, e) =>
            {
                // DispatcherPriority.Loaded guarantees ActualWidth/Height are non-zero
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
                {
                    try
                    {
                        // Compute pixel-accurate dimensions
                        var dpi = VisualTreeHelper.GetDpi(this);
                        int w = Math.Max(800, (int)(this.ActualWidth * dpi.DpiScaleX));
                        int h = Math.Max(600, (int)(this.ActualHeight * dpi.DpiScaleY));

                        System.Diagnostics.Debug.WriteLine($"SessionHostControl [EmbeddedControl]: Resizing to {w}x{h} then connecting.");

                        // 1. Give the control its size BEFORE Connect()
                        host.Resize(w, h);

                        // 2. Now connect — ActiveX has a valid surface
                        host.Connect();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"SessionHostControl: Connect failed: {ex.Message}");
                    }
                });
            };

            // Debounce resize events after initial connection
            var resizeTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(300)
            };

            resizeTimer.Tick += (s, e) =>
            {
                resizeTimer.Stop();
                if (this.ActualWidth > 0 && this.ActualHeight > 0)
                {
                    try
                    {
                        var dpi = VisualTreeHelper.GetDpi(this);
                        int pixelWidth = (int)(this.ActualWidth * dpi.DpiScaleX);
                        int pixelHeight = (int)(this.ActualHeight * dpi.DpiScaleY);
                        host.Resize(pixelWidth, pixelHeight);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"resizeTimer Tick Exception: {ex.Message}");
                    }
                }
            };

            this.SizeChanged += (s, e) =>
            {
                resizeTimer.Stop();
                resizeTimer.Start();
            };

            this.Unloaded += (s, e) => resizeTimer.Stop();
            return;
        }

        // Fallback: Win32 SetParent embedding (RDP STA-thread path)
        _containerPanel = new WinForms.Panel
        {
            BackColor = System.Drawing.Color.Black,
            Dock = WinForms.DockStyle.Fill
        };

        _winFormsHost = new WindowsFormsHost
        {
            Child = _containerPanel
        };

        this.Content = _winFormsHost;

        // Fires when WinForms handle is fully created (guaranteed before rendering)
        _containerPanel.HandleCreated += (s, args) =>
        {
            // Grab current pixel dimensions from WPF (may be zero at this point)
            // We'll do the definitive resize after WPF has laid out.
            host.Attach(_containerPanel.Handle);
        };

        // Wait for WPF layout to complete, THEN resize and connect
        _winFormsHost.Loaded += (s, e) =>
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                try
                {
                    if (_containerPanel?.IsHandleCreated == true && host != null)
                    {
                        var dpi = VisualTreeHelper.GetDpi(this);
                        int w = Math.Max(1, (int)(this.ActualWidth * dpi.DpiScaleX));
                        int h = Math.Max(1, (int)(this.ActualHeight * dpi.DpiScaleY));

                        // Resize the hosted window to fill the container exactly
                        host.Resize(w, h);

                        // Now the ActiveX has a valid surface — safe to connect
                        host.Connect();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"WinFormsHost Loaded Exception: {ex.Message}");
                }
            });
        };

        // Debounce resize events so we don’t spam the ActiveX on every pixel
        var fallbackResizeTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };

        fallbackResizeTimer.Tick += (s, e) =>
        {
            fallbackResizeTimer.Stop();
            if (this.ActualWidth > 0 && this.ActualHeight > 0)
            {
                try
                {
                    var dpi = VisualTreeHelper.GetDpi(this);
                    int w = (int)(this.ActualWidth * dpi.DpiScaleX);
                    int h = (int)(this.ActualHeight * dpi.DpiScaleY);
                    host.Resize(w, h);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"fallbackResizeTimer Tick Exception: {ex.Message}");
                }
            }
        };

        this.SizeChanged += (s, e) =>
        {
            fallbackResizeTimer.Stop();
            fallbackResizeTimer.Start();
        };

        this.Unloaded += (s, e) => fallbackResizeTimer.Stop();
    }

    // ─────────────────────────────────────────────────────────────────
    // WinForms IMessageFilter for RDP ActiveX Shortcut Interception
    // ─────────────────────────────────────────────────────────────────
    private sealed class RdpShortcutMessageFilter : WinForms.IMessageFilter
    {
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;

        public bool PreFilterMessage(ref WinForms.Message m)
        {
            if (m.Msg == WM_KEYDOWN || m.Msg == WM_SYSKEYDOWN)
            {
                bool isCtrl = (WinForms.Control.ModifierKeys & WinForms.Keys.Control) == WinForms.Keys.Control;
                bool isShift = (WinForms.Control.ModifierKeys & WinForms.Keys.Shift) == WinForms.Keys.Shift;
                var key = (WinForms.Keys)(int)m.WParam;

                if (isCtrl)
                {
                    switch (key)
                    {
                        case WinForms.Keys.P:
                            return DispatchToWpf(vm =>
                            {
                                if (vm.ShowCommandPaletteCommand.CanExecute(null))
                                {
                                    vm.ShowCommandPaletteCommand.Execute(null);
                                }
                            });

                        case WinForms.Keys.T:
                            return DispatchToWpf(vm =>
                            {
                                if (vm.StartLocalTerminalCommand.CanExecute(null))
                                {
                                    vm.StartLocalTerminalCommand.Execute(null);
                                }
                            });

                        case WinForms.Keys.W:
                            return DispatchToWpf(vm =>
                            {
                                if (vm.SelectedSession?.CloseCommand.CanExecute(null) == true)
                                {
                                    vm.SelectedSession.CloseCommand.Execute(null);
                                }
                            });

                        case WinForms.Keys.Tab:
                            if (isShift)
                            {
                                return DispatchToWpf(vm =>
                                {
                                    if (vm.PreviousTabCommand.CanExecute(null))
                                    {
                                        vm.PreviousTabCommand.Execute(null);
                                    }
                                });
                            }
                            else
                            {
                                return DispatchToWpf(vm =>
                                {
                                    if (vm.NextTabCommand.CanExecute(null))
                                    {
                                        vm.NextTabCommand.Execute(null);
                                    }
                                });
                            }
                    }
                }
            }

            return false;
        }

        private static bool DispatchToWpf(Action<MainWindowViewModel> action)
        {
            var app = System.Windows.Application.Current;
            if (app != null)
            {
                app.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (app.MainWindow?.DataContext is MainWindowViewModel rootVm)
                    {
                        action(rootVm);
                    }
                }));
                return true; // Intercept & swallow message from remote RDP
            }
            return false;
        }
    }
}

