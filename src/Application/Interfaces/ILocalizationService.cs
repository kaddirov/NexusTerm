// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: ILocalizationService.cs
// Layer: Application
// Responsibility: Abstraction for localized string retrieval and formatting
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Provides an abstraction for resolving localized UI strings and exception messages.
/// </summary>
public interface ILocalizationService
{
    /// <summary>
    /// Gets the current language code (e.g. 'fr', 'en', 'ar').
    /// </summary>
    string CurrentLanguage { get; }

    /// <summary>
    /// Event triggered when the current language changes.
    /// </summary>
    event Action<string>? LanguageChanged;

    /// <summary>
    /// Applies the specified language globally to the application.
    /// </summary>
    void ApplyLanguage(string languageCode);

    /// <summary>
    /// Retrieves a localized string for the specified key, with a fallback if not found.
    /// </summary>
    string GetString(string key, string fallback = "");

    /// <summary>
    /// Formats a localized string resource with the specified arguments.
    /// </summary>
    string Format(string key, params object[] args);

    /// <summary>
    /// Translates raw exceptions into friendly localized messages.
    /// </summary>
    string LocalizeException(Exception ex);
}
