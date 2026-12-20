// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: IDialogService.cs
// Layer: Application
// Responsibility: Abstraction for UI modal prompts and messages
// Immutability: Stateless (service interface)
// Thread Safety: Implementation-dependent
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System.Threading.Tasks;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Provides an abstraction for user dialogs, prompts, and confirmation messages.
/// </summary>
public interface IDialogService
{
    /// <summary>
    /// Prompts the user for a text input.
    /// </summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Prompt message description.</param>
    /// <param name="defaultResponse">Default response text.</param>
    /// <returns>The user-entered string, or null if cancelled.</returns>
    Task<string?> ShowPromptAsync(string title, string message, string defaultResponse = "");

    /// <summary>
    /// Shows a confirmation dialog with Yes/No or OK/Cancel choices.
    /// </summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Confirmation question or message.</param>
    /// <returns>True if confirmed, false otherwise.</returns>
    Task<bool> ShowConfirmationAsync(string title, string message);

    /// <summary>
    /// Shows an informational or error message to the user.
    /// </summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Message to display.</param>
    /// <param name="isError">True if this is an error alert.</param>
    Task ShowMessageAsync(string title, string message, bool isError = false);

    /// <summary>
    /// Prompts the user to select an existing file.
    /// </summary>
    /// <param name="filter">File dialog filter (e.g., 'All files (*.*)|*.*').</param>
    /// <param name="title">Dialog title.</param>
    /// <returns>Selected file path, or null if cancelled.</returns>
    Task<string?> ShowOpenFileDialogAsync(string filter = "All files (*.*)|*.*", string? title = null);

    /// <summary>
    /// Prompts the user to select multiple files.
    /// </summary>
    /// <param name="filter">File dialog filter.</param>
    /// <param name="title">Dialog title.</param>
    /// <returns>Array of selected file paths, or empty array if cancelled.</returns>
    Task<string[]> ShowOpenMultipleFilesDialogAsync(string filter = "All files (*.*)|*.*", string? title = null);

    /// <summary>
    /// Prompts the user to select or specify a file path to save.
    /// </summary>
    /// <param name="defaultFileName">Default filename.</param>
    /// <param name="filter">File dialog filter.</param>
    /// <param name="defaultExt">Default extension.</param>
    /// <param name="title">Dialog title.</param>
    /// <returns>Selected file path, or null if cancelled.</returns>
    Task<string?> ShowSaveFileDialogAsync(string? defaultFileName = null, string filter = "All files (*.*)|*.*", string? defaultExt = null, string? title = null);

    /// <summary>
    /// Prompts the user to create a new folder with a name and an optional icon key.
    /// </summary>
    /// <param name="defaultName">Default folder name.</param>
    /// <returns>Tuple of (FolderName, IconKey), or null if cancelled.</returns>
    Task<(string Name, string IconKey)?> ShowNewFolderDialogAsync(string defaultName = "Nouveau dossier");

    /// <summary>
    /// Prompts the user to pick an icon from the icon catalog.
    /// </summary>
    /// <returns>Selected icon key, or null if cancelled.</returns>
    Task<string?> ShowIconPickerDialogAsync();
}
