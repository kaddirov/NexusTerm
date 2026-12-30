using System.Security;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Orchestrates the global backup and restoration of application configuration.
/// </summary>
public interface IConfigurationBackupService
{
    /// <summary>
    /// Exports settings, sessions, and optionally a filtered subset of credentials to a secure encrypted file.
    /// </summary>
    /// <param name="filePath">Target path for the .ntbx file.</param>
    /// <param name="password">The user-provided master password for the export.</param>
    /// <param name="selectedCredentialIds">Optional credential IDs to export with full secrets. When null, all credentials are exported with secrets. Unselected credentials are exported as stubs (ID, name, supported protocols, and icon key only, with empty username and password, and no private key).</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task ExportAsync(string filePath, string password, IReadOnlyCollection<Guid>? selectedCredentialIds = null);

    /// <summary>
    /// Restores the application state from a secure encrypted backup file.
    /// </summary>
    /// <param name="filePath">Path to the .ntbx file.</param>
    /// <param name="password">The master password protecting the backup.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task ImportAsync(string filePath, string password);
}
