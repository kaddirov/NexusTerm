namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Defines methods for AES-256 authenticated encryption.
/// </summary>
public interface IAesEncryptionService
{
    /// <summary>
    /// Encrypts data using AES-GCM with a password-derived key.
    /// </summary>
    /// <param name="data">The raw data to encrypt.</param>
    /// <param name="password">The master password to use for encryption.</param>
    /// <returns>The encrypted data with salt and nonce.</returns>
    byte[] Encrypt(byte[] data, string password);

    /// <summary>
    /// Decrypts data using AES-GCM with a password-derived key.
    /// </summary>
    /// <param name="data">The encrypted data.</param>
    /// <param name="password">The master password used during encryption.</param>
    /// <returns>The decrypted raw data.</returns>
    byte[] Decrypt(byte[] data, string password);
}
