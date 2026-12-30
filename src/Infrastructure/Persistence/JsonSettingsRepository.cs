using System.IO;
using System.Text.Json;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;

namespace NexusTerm.Infrastructure.Persistence;

/// <summary>
/// A repository that persists settings in a JSON file in the AppData folder.
/// </summary>
public class JsonSettingsRepository : ISettingsRepository
{
    private readonly string _settingsFilePath;
    private readonly object _fileLock = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonSettingsRepository"/> class.
    /// </summary>
    public JsonSettingsRepository()
    {
        _settingsFilePath = NexusTerm.Domain.Common.AppDataPaths.SettingsFilePath;
        string? dir = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    /// <summary>
    /// Loads the settings from the JSON file. If the file doesn't exist or fails to load, returns default settings.
    /// </summary>
    /// <returns>The loaded AppSettings.</returns>
    public AppSettings LoadSettings()
    {
        lock (_fileLock)
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new AppSettings();
            }

            try
            {
                string json = File.ReadAllText(_settingsFilePath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load settings: {ex.Message}");
                return new AppSettings();
            }
        }
    }

    /// <summary>
    /// Saves the current settings to the JSON file.
    /// </summary>
    /// <param name="settings">The settings to save.</param>
    public void SaveSettings(AppSettings settings)
    {
        lock (_fileLock)
        {
            string tempFilePath = _settingsFilePath + $".{Guid.NewGuid():N}.tmp";
            try
            {
                string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(tempFilePath, json);
                File.Move(tempFilePath, _settingsFilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                if (File.Exists(tempFilePath))
                {
                    try { File.Delete(tempFilePath); } catch { }
                }
                System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
            }
        }
    }
}
