// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: IIconService.cs
// Layer: Application
// Responsibility: Interface for icon library and custom icon management
// =====================================================================

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Defines a service for managing and resolving icons (internal and user-defined).
/// </summary>
public interface IIconService
{
    /// <summary>
    /// Retrieves a list of all available icon keys.
    /// </summary>
    /// <returns>A collection of icon keys (e.g., "internal:ssh", "user:my-icon").</returns>
    Task<IEnumerable<string>> GetAvailableIconsAsync();

    /// <summary>
    /// Resolves an icon key to a local filesystem path or resource URI.
    /// </summary>
    /// <param name="iconKey">The unique icon identifier.</param>
    /// <returns>A URI or file path that can be used as an Image source.</returns>
    Task<string> GetIconPathAsync(string iconKey);

    /// <summary>
    /// Registers a new user-defined icon by copying it to the internal storage.
    /// </summary>
    /// <param name="sourceFilePath">The path to the original icon file.</param>
    /// <returns>The newly generated icon key.</returns>
    Task<string> RegisterUserIconAsync(string sourceFilePath);

    /// <summary>
    /// Deletes a user-defined icon.
    /// </summary>
    /// <param name="iconKey">The key of the icon to remove.</param>
    Task DeleteUserIconAsync(string iconKey);

    /// <summary>
    /// Renames a user-defined icon.
    /// </summary>
    /// <param name="iconKey">The key of the icon to rename.</param>
    /// <param name="newName">The new display name of the icon.</param>
    /// <returns>The newly generated icon key.</returns>
    Task<string> RenameUserIconAsync(string iconKey, string newName);
}
