namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Manages an optional master password layer on top of DPAPI for defense-in-depth.
/// </summary>
public interface IMasterPasswordService
{
    /// <summary>
    /// Gets whether a master password is currently configured.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Gets whether the vault is currently unlocked (or if no master password is configured).
    /// </summary>
    bool IsUnlocked { get; }

    /// <summary>
    /// Configures a new master password and unlocks the service.
    /// </summary>
    void Configure(string masterPassword);

    /// <summary>
    /// Attempts to unlock using the provided master password.
    /// </summary>
    bool Unlock(string masterPassword);

    /// <summary>
    /// Locks the service, clearing the in-memory master password.
    /// </summary>
    void Lock();

    /// <summary>
    /// Protects plaintext bytes with the master password if configured.
    /// </summary>
    byte[] Protect(byte[] plaintext);

    /// <summary>
    /// Unprotects bytes with the master password if configured.
    /// </summary>
    byte[] Unprotect(byte[] protectedData);
}
