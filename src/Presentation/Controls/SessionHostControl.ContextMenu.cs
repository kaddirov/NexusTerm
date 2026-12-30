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
    private void WebView_ContextMenuRequested(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuRequestedEventArgs e)
    {
        if (_webView == null)
        {
            return;
        }

        var items = e.MenuItems;

        bool hasCopy = false;
        bool hasPaste = false;
        bool hasSelectAll = false;

        for (int i = items.Count - 1; i >= 0; i--)
        {
            var item = items[i];
            string label = item.Label?.ToLower() ?? string.Empty;
            bool isCopy = item.Name == "copy" || (string.IsNullOrEmpty(item.Name) && label.Contains("copier"));
            bool isPaste = item.Name == "paste" || (string.IsNullOrEmpty(item.Name) && label.Contains("coller"));
            bool isSelectAll = item.Name == "selectAll" || (string.IsNullOrEmpty(item.Name) && (label.Contains("sélectionner tout") || label.Contains("select all")));

            if (isCopy)
            {
                hasCopy = true;
            }

            if (isPaste)
            {
                hasPaste = true;
            }

            if (isSelectAll)
            {
                hasSelectAll = true;
            }

            if (!isCopy && !isPaste && !isSelectAll)
            {
                items.RemoveAt(i);
            }
        }

        // Ensure Copy, Paste, and Select All are always present in the SSH context menu
        // even if WebView2 omits them after a copy/paste (e.g. when selection or focus changes).
        int insertIndex = 0;
        if (!hasCopy)
        {
            var copyItem = _webView.CoreWebView2.Environment.CreateContextMenuItem(
                LocalizationManager.GetString("Term_Copy", "Copier"), null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command);
            copyItem.CustomItemSelected += (send, args) =>
            {
                _webView.CoreWebView2.ExecuteScriptAsync(
                    "if (window.term && window.term.hasSelection()) { navigator.clipboard.writeText(window.term.getSelection()).catch(() => document.execCommand('copy')); }");
            };
            items.Insert(insertIndex++, copyItem);
        }
        else
        {
            insertIndex++;
        }

        if (!hasPaste)
        {
            var pasteItem = _webView.CoreWebView2.Environment.CreateContextMenuItem(
                LocalizationManager.GetString("Term_Paste", "Coller"), null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command);
            pasteItem.CustomItemSelected += (send, args) =>
            {
                if (System.Windows.Clipboard.ContainsText())
                {
                    string text = System.Windows.Clipboard.GetText();
                    if (!string.IsNullOrEmpty(text))
                    {
                        Host?.SendInput(text);
                    }
                }
            };
            items.Insert(insertIndex++, pasteItem);
        }
        else
        {
            insertIndex++;
        }

        if (!hasSelectAll)
        {
            var selectAllItem = _webView.CoreWebView2.Environment.CreateContextMenuItem(
                LocalizationManager.GetString("Term_SelectAll", "Sélectionner tout"), null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command);
            selectAllItem.CustomItemSelected += (send, args) =>
            {
                _webView.CoreWebView2.ExecuteScriptAsync("if (window.term) window.term.selectAll();");
            };
            items.Insert(insertIndex, selectAllItem);
        }

        var separator = _webView.CoreWebView2.Environment.CreateContextMenuItem(
            "", null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Separator);
        items.Add(separator);

        var clearItem = _webView.CoreWebView2.Environment.CreateContextMenuItem(
            LocalizationManager.GetString("Term_Clear", "Effacer le terminal"), null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command);
        clearItem.CustomItemSelected += (send, args) =>
        {
            _webView.CoreWebView2.ExecuteScriptAsync("if (window.clearTerminal) window.clearTerminal();");
        };
        items.Add(clearItem);

        // Add "Load Root" if we are not root and protocol is SSH
        bool isRoot = false;
        var sessionVm = DataContext as SessionEntryViewModel;

        // 1. Check live prompt directly from terminal buffer asynchronously received
        if (!string.IsNullOrWhiteSpace(_lastActivePrompt))
        {
            string trimmed = _lastActivePrompt.Trim();
            if (trimmed.StartsWith("root@", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("root:", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("#") ||
                trimmed.Contains("root@") ||
                trimmed.Contains("(root)"))
            {
                isRoot = true;
            }
        }

        // 2. Check detected remote user from ViewModel or Host
        if (!isRoot)
        {
            if (sessionVm != null && !string.IsNullOrWhiteSpace(sessionVm.RemoteUser))
            {
                if (sessionVm.RemoteUser.Trim().Equals("root", StringComparison.OrdinalIgnoreCase))
                {
                    isRoot = true;
                }
            }
            else if (Host != null && !string.IsNullOrEmpty(Host.RemoteOsInfo))
            {
                var parts = Host.RemoteOsInfo.Split('|');
                if (parts.Length > 0 && parts[^1].Trim().Equals("root", StringComparison.OrdinalIgnoreCase))
                {
                    isRoot = true;
                }
            }
        }

        // 3. Check session credential / default username
        if (!isRoot && sessionVm != null)
        {
            if (sessionVm.Session == null || !sessionVm.Session.CredentialId.HasValue)
            {
                // Default SSH connection without credential ID uses root
                isRoot = true;
            }
        }

        // Detect remote OS family if available
        string remoteOsRaw = string.Empty;
        if (sessionVm != null && !string.IsNullOrWhiteSpace(sessionVm.RemoteOsInfo))
        {
            remoteOsRaw = sessionVm.RemoteOsInfo;
        }
        else if (Host != null && !string.IsNullOrWhiteSpace(Host.RemoteOsInfo))
        {
            remoteOsRaw = Host.RemoteOsInfo;
        }

        // If OS is not yet reliably detected when the context menu opens, sniff the buffered stream synchronously
        if (sessionVm != null && !sessionVm.IsNetworkDevice &&
            (string.IsNullOrWhiteSpace(remoteOsRaw) || remoteOsRaw.StartsWith("Linux", StringComparison.OrdinalIgnoreCase) || remoteOsRaw.StartsWith("Inconnu", StringComparison.OrdinalIgnoreCase)))
        {
            string bufferedText;
            lock (_sniffLock)
            {
                bufferedText = _sniffBuffer.ToString();
            }

            if (!string.IsNullOrWhiteSpace(bufferedText))
            {
                string clean = AnsiRegex.Replace(bufferedText, "");
                clean = System.Text.RegularExpressions.Regex.Replace(clean, @"[\x00-\x08\x0B\x0C\x0E-\x1F]+", "");
                if (!string.IsNullOrWhiteSpace(clean))
                {
                    var detected = NexusTerm.Application.Services.NetworkDeviceDetector.SniffFromStream(clean, Host?.ServerVersion);
                    if (detected != null)
                    {
                        remoteOsRaw = detected.ToDelimitedString();
                        sessionVm.RemoteOsInfo = remoteOsRaw;
                    }
                }
            }
        }

        string detectedDistro = string.Empty;
        if (!string.IsNullOrEmpty(remoteOsRaw))
        {
            var parts = remoteOsRaw.Split('|');
            if (parts.Length > 0)
            {
                detectedDistro = parts[0].ToLowerInvariant();
            }
        }

        bool isCisco = detectedDistro.Contains("cisco");
        bool isHuawei = detectedDistro.Contains("huawei") || detectedDistro.Contains("vrp") || detectedDistro.Contains("h3c");
        bool isJunos = detectedDistro.Contains("juniper") || detectedDistro.Contains("junos");
        bool isMikroTik = detectedDistro.Contains("mikrotik") || detectedDistro.Contains("routeros");
        bool isAruba = detectedDistro.Contains("aruba") || detectedDistro.Contains("procurve") || detectedDistro.Contains("hp") || detectedDistro.Contains("provision") || detectedDistro.Contains("hewlett packard");
        bool isFortinet = detectedDistro.Contains("fortinet") || detectedDistro.Contains("fortios") || detectedDistro.Contains("fortigate");
        bool isArista = detectedDistro.Contains("arista") || detectedDistro.Contains("eos");
        bool isNetworkDev = sessionVm?.IsNetworkDevice == true || isCisco || isHuawei || isJunos || isMikroTik || isAruba || isFortinet || isArista;

        // ─── Quick Commands Library Submenu ───
        try
        {
            var app = (App)System.Windows.Application.Current;
            var commandService = app.ServiceProvider.GetService(typeof(ICommandLibraryService)) as ICommandLibraryService;
            if (commandService != null)
            {
                var allCommands = commandService.GetAllCommands();
                if (allCommands.Count > 0)
                {
                    string cacheKey = $"{detectedDistro}:{isNetworkDev}:{allCommands.Count}";
                    if (!s_cachedCommandGroups.TryGetValue(cacheKey, out var allowedGroups))
                    {
                        allowedGroups = new List<(string DisplayName, List<CommandSnippet> Snippets)>();
                        var grouped = allCommands.GroupBy(c => string.IsNullOrWhiteSpace(c.Category) ? "Général" : c.Category);

                        foreach (var group in grouped)
                        {
                            string catKey = group.Key;
                            if (!NexusTerm.Application.Services.NetworkDeviceDetector.IsCategoryAllowed(catKey, detectedDistro, isNetworkDev))
                            {
                                continue;
                            }

                            string displayCategoryName = catKey;
                            if (!string.IsNullOrEmpty(detectedDistro))
                            {
                                if (catKey.Contains("Paquets (", StringComparison.OrdinalIgnoreCase))
                                {
                                    displayCategoryName = "Gestion des paquets";
                                }
                                else if (catKey.Contains("Réseau (", StringComparison.OrdinalIgnoreCase))
                                {
                                    displayCategoryName = "Commandes Switch / Routeur";
                                }
                            }

                            allowedGroups.Add((displayCategoryName, group.ToList()));
                        }

                        // Keep cache bounded
                        if (s_cachedCommandGroups.Count > 30)
                        {
                            s_cachedCommandGroups.Clear();
                        }

                        s_cachedCommandGroups[cacheKey] = allowedGroups;
                    }

                    if (allowedGroups.Count > 0)
                    {
                        var cmdSubmenu = _webView.CoreWebView2.Environment.CreateContextMenuItem(
                            LocalizationManager.GetString("Term_QuickCommands", "Commandes rapides"), null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Submenu);

                        foreach (var (displayCategoryName, snippets) in allowedGroups)
                        {
                            var categorySubmenu = _webView.CoreWebView2.Environment.CreateContextMenuItem(
                                displayCategoryName, null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Submenu);

                            foreach (var snippet in snippets)
                            {
                                var snippetRef = snippet;
                                string displayLabel = snippetRef.Title;
                                if (snippetRef.ExtractParameters().Count > 0)
                                {
                                    displayLabel += " (…)";
                                }

                                var cmdItem = _webView.CoreWebView2.Environment.CreateContextMenuItem(
                                    displayLabel, null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command);

                                cmdItem.CustomItemSelected += async (s, a) =>
                                {
                                    await ExecuteCommandSnippetAsync(snippetRef);
                                };

                                categorySubmenu.Children.Add(cmdItem);
                            }

                            cmdSubmenu.Children.Add(categorySubmenu);
                        }

                        items.Add(cmdSubmenu);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to build quick commands menu: {ex.Message}");
        }

        // Only show "Load Root" (sudo elevation) on Linux/Unix servers, NEVER on network switches or routers
        if (!isRoot && !isNetworkDev && Host != null && Host.IsNativeTerminal)
        {
            var rootItem = _webView.CoreWebView2.Environment.CreateContextMenuItem(
                LocalizationManager.GetString("Term_LoadRoot", "Load Root"), null, Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command);
            rootItem.CustomItemSelected += async (send, args) =>
            {
                await LoadRootAsync();
            };
            items.Add(rootItem);
        }
    }

    private async Task ExecuteCommandSnippetAsync(CommandSnippet snippet)
    {
        if (Host == null || snippet == null)
        {
            return;
        }

        var parameters = snippet.ExtractParameters();

        if (parameters.Count == 0)
        {
            // Direct execution without parameters
            Host.SendInput(snippet.CommandText + "\r");
        }
        else
        {
            // Open parameters dialog
            await Dispatcher.InvokeAsync(() =>
            {
                var dialog = new Views.CommandParametersDialog(snippet)
                {
                    Owner = System.Windows.Application.Current.MainWindow
                };

                if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FinalCommand))
                {
                    Host.SendInput(dialog.FinalCommand + "\r");
                }
            });
        }
    }

    private async Task LoadRootAsync()
    {
        var hostRef = Host;
        if (hostRef == null)
        {
            return;
        }

        var sessionVm = DataContext as SessionEntryViewModel;
        var session = sessionVm?.Session;

        try
        {
            var app = (App)System.Windows.Application.Current;

            // 1. Check for stored credential
            if (session != null && session.CredentialId.HasValue)
            {
                var credentialRepository = (ICredentialRepository)app.ServiceProvider.GetRequiredService(typeof(ICredentialRepository));
                var vault = (IDpapiVault)app.ServiceProvider.GetRequiredService(typeof(IDpapiVault));
                var credential = await credentialRepository.GetByIdAsync(session.CredentialId.Value);
                if (credential != null)
                {
                    using var securePassword = await vault.DecryptAsync(credential.EncryptedPassword);
                    await ExecuteSudoElevationAsync(hostRef, securePassword.UseAsCharArray);
                    return;
                }
            }

            // 2. Fallback: ask user for sudo password interactively
            var dialogService = app.ServiceProvider.GetService(typeof(IDialogService)) as IDialogService;
            if (dialogService != null)
            {
                string? sudoPass = await dialogService.ShowPromptAsync("Élévation Root", "Entrez le mot de passe sudo :");
                if (!string.IsNullOrEmpty(sudoPass))
                {
                    char[] passChars = sudoPass.ToCharArray();
                    try
                    {
                        await ExecuteSudoElevationAsync(hostRef, action => action(passChars));
                    }
                    finally
                    {
                        Array.Clear(passChars, 0, passChars.Length);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load root: {ex.Message}");
        }
    }

    private async Task ExecuteSudoElevationAsync(ISessionHost hostRef, Action<Action<char[]>> passwordProvider)
    {
        var tcsPrompt = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Unique prompt token to unambiguously detect when sudo is awaiting password
        string token = $"__NX_SUDO_PROMPT_{Guid.NewGuid():N}__";

        void OnData(string data)
        {
            if (data.Contains(token) || data.Contains("password") || data.Contains("Mot de passe") || data.Contains("[sudo]"))
            {
                tcsPrompt.TrySetResult(true);
            }
        }

        hostRef.DataReceived += OnData;
        try
        {
            // Send sudo su with explicit custom prompt to avoid ambiguous terminal state
            hostRef.SendInput($"sudo -p \"{token}\" su\r");

            // Wait until the remote host explicitly renders the prompt (timeout 3s max)
            var completedTask = await Task.WhenAny(tcsPrompt.Task, Task.Delay(3000));
            if (completedTask != tcsPrompt.Task)
            {
                // Fallback slight safety delay if banner was suppressed or skipped
                await Task.Delay(200);
            }
            else
            {
                // Give PTY 50ms to ensure stdin echo is disabled
                await Task.Delay(50);
            }

            // Feed password with zeroed array
            passwordProvider(chars =>
            {
                hostRef.SendInput(new string(chars) + "\r");
            });
        }
        finally
        {
            hostRef.DataReceived -= OnData;
        }
    }

}

