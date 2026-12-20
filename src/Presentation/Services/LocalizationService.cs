// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: LocalizationService.cs
// Layer: Presentation
// Responsibility: Bridges ILocalizationService to LocalizationManager
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Implements <see cref="ILocalizationService"/> by delegating to the static <see cref="LocalizationManager"/>.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    /// <inheritdoc/>
    public string CurrentLanguage => LocalizationManager.CurrentLanguage;

    /// <inheritdoc/>
    public event Action<string>? LanguageChanged
    {
        add => LocalizationManager.LanguageChanged += value;
        remove => LocalizationManager.LanguageChanged -= value;
    }

    /// <inheritdoc/>
    public void ApplyLanguage(string languageCode) =>
        LocalizationManager.ApplyLanguage(languageCode);

    /// <inheritdoc/>
    public string GetString(string key, string fallback = "") =>
        LocalizationManager.GetString(key, fallback);

    /// <inheritdoc/>
    public string Format(string key, params object[] args) =>
        LocalizationManager.Format(key, args);

    /// <inheritdoc/>
    public string LocalizeException(Exception ex) =>
        LocalizationManager.LocalizeException(ex);
}
