using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Defines the repository interface for managing application settings.
/// </summary>
public interface ISettingsRepository
{
    /// <summary>
    /// Loads the current application settings.
    /// </summary>
    /// <returns>The loaded <see cref="AppSettings"/>.</returns>
    AppSettings LoadSettings();

    /// <summary>
    /// Saves the provided application settings.
    /// </summary>
    /// <param name="settings">The <see cref="AppSettings"/> to save.</param>
    void SaveSettings(AppSettings settings);
}
