using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Service responsible for managing application-wide language and localization dynamically.
/// Supports English (en), French (fr), and Arabic (ar) with automatic RTL (Right-to-Left) adjustment.
/// </summary>
public static class LocalizationManager
{
    private const string StringsDictionaryPrefix = "pack://application:,,,/NexusTerm;component/Resources/Localization/Strings.";

    public static string CurrentLanguage { get; private set; } = "fr";

    public static event Action<string>? LanguageChanged;

    public static IReadOnlyList<LanguageOption> AvailableLanguages { get; } = new List<LanguageOption>
    {
        new("Français", "fr"),
        new("English", "en"),
        new("العربية", "ar")
    };

    /// <summary>
    /// Applies the specified language to the application's global resource dictionaries
    /// and adjusts window flow directions (RTL for Arabic, LTR for others).
    /// </summary>
    public static void ApplyLanguage(string languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            languageCode = "fr";
        }

        languageCode = languageCode.ToLowerInvariant().Trim();
        if (languageCode != "fr" && languageCode != "en" && languageCode != "ar")
        {
            languageCode = "fr";
        }

        CurrentLanguage = languageCode;

        // Set thread culture
        try
        {
            var culture = new CultureInfo(languageCode switch
            {
                "en" => "en-US",
                "ar" => "ar-DZ",
                _ => "fr-FR"
            });
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to set thread culture: {ex.Message}");
        }

        // Apply resource dictionary
        var uri = new Uri($"{StringsDictionaryPrefix}{languageCode}.xaml", UriKind.Absolute);
        var newDict = new ResourceDictionary { Source = uri };

        var app = System.Windows.Application.Current;
        if (app != null)
        {
            var mergedDicts = app.Resources.MergedDictionaries;
            var existingStringsDict = mergedDicts
                .FirstOrDefault(d => d.Source != null && d.Source.OriginalString.Contains("Strings."));

            if (existingStringsDict != null)
            {
                int index = mergedDicts.IndexOf(existingStringsDict);
                mergedDicts[index] = newDict;
            }
            else
            {
                mergedDicts.Insert(0, newDict);
            }

            // Adjust FlowDirection for active windows (RTL for Arabic)
            var flowDirection = languageCode == "ar" ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;
            foreach (Window window in app.Windows)
            {
                window.FlowDirection = flowDirection;
            }
        }

        LanguageChanged?.Invoke(languageCode);
    }

    /// <summary>
    /// Retrieves a localized string resource by key from the application resources.
    /// </summary>
    public static string GetString(string key, string fallback = "")
    {
        var app = System.Windows.Application.Current;
        if (app != null && app.Resources.Contains(key))
        {
            return app.Resources[key]?.ToString() ?? fallback;
        }
        return fallback;
    }

    /// <summary>
    /// Retrieves a localized string format template and formats it with provided arguments.
    /// </summary>
    public static string Format(string key, params object[] args)
    {
        string template = GetString(key);
        if (string.IsNullOrEmpty(template))
        {
            return string.Empty;
        }

        try
        {
            return string.Format(template, args);
        }
        catch
        {
            return template;
        }
    }

    /// <summary>
    /// Translates raw exceptions (SSH.NET, Sockets, RDP, timeouts) into user-friendly localized messages.
    /// </summary>
    public static string LocalizeException(Exception ex)
    {
        if (ex == null)
        {
            return string.Empty;
        }

        // Extract root or meaningful inner exception if aggregate or generic
        Exception target = ex;
        if (target is AggregateException agg && agg.InnerExceptions.Count > 0)
        {
            target = agg.InnerExceptions[0];
        }

        string msg = target.Message ?? string.Empty;

        if (target is TimeoutException || msg.Contains("timed out", StringComparison.OrdinalIgnoreCase) || msg.Contains("Délai", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_ConnectionTimeout", "Délai d'attente dépassé (Timeout).");
        }

        if (msg.Contains("The session has been disconnected", StringComparison.OrdinalIgnoreCase) || msg.Contains("session has been disconnected", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_SessionDisconnectedGeneral", "La session a été déconnectée.");
        }

        if (msg.Contains("Terminal error", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_TerminalError", "Erreur du terminal.");
        }

        if (msg.StartsWith("Process exited with code:", StringComparison.OrdinalIgnoreCase))
        {
            string codeStr = msg.Substring("Process exited with code:".Length).Trim();
            return Format("Msg_ProcessExited", codeStr);
        }

        if (msg.Contains("Authentication failed", StringComparison.OrdinalIgnoreCase) || msg.Contains("authentification", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_AuthFailed", "Échec de l'authentification. Vérifiez vos identifiants.");
        }

        if (target is System.Net.Sockets.SocketException ||
            msg.Contains("Unable to reach", StringComparison.OrdinalIgnoreCase) ||
            msg.Contains("No connection could be made", StringComparison.OrdinalIgnoreCase) ||
            msg.Contains("Network is unreachable", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_HostUnreachable", "Hôte distant inaccessible. Vérifiez l'adresse et l'état du réseau.");
        }

        if (msg.Contains("Connection reset by peer", StringComparison.OrdinalIgnoreCase) || msg.Contains("reset by peer", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_ConnectionReset", "Connexion interrompue par le serveur distant.");
        }

        if (msg.Contains("Server unexpectedly closed network connection", StringComparison.OrdinalIgnoreCase) || msg.Contains("closed network connection", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_ConnectionClosedByServer", "Le serveur a fermé la connexion de manière inattendue.");
        }

        if (msg.Contains("An established connection was aborted", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_ConnectionAborted", "Connexion interrompue par la machine locale.");
        }

        if (msg.Contains("Access is denied", StringComparison.OrdinalIgnoreCase) || msg.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_AccessDenied", "Accès refusé. Vérifiez vos permissions et identifiants.");
        }

        if (msg.Contains("RDP connection disconnected with code", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_RdpDisconnected", "La session RDP a été fermée.");
        }

        if (msg.Contains("Host key", StringComparison.OrdinalIgnoreCase) || msg.Contains("clé d'hôte", StringComparison.OrdinalIgnoreCase))
        {
            return GetString("Msg_HostKeyRejected", "Clé d'hôte SSH rejetée ou modifiée.");
        }

        if (target is OperationCanceledException)
        {
            return GetString("Msg_OperationCanceled", "Opération annulée par l'utilisateur.");
        }

        return msg;
    }
}

public sealed record LanguageOption(string DisplayName, string Code);
