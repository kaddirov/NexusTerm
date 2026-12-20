using System.Security.Cryptography;
using System.Text;
using System.IO;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Infrastructure.Security;

/// <summary>
/// Implements IAesEncryptionService using AES-GCM and PBKDF2 for password-based key derivation.
/// </summary>
public sealed class AesEncryptionService : IAesEncryptionService
{
    private const int KeySize = 256; // bits
    private const int KeySizeBytes = KeySize / 8;
    private const int TagSize = 16;  // bytes (128 bits for AES-GCM)
    private const int NonceSize = 12; // bytes (standard for AES-GCM)
    private const int SaltSize = 16;  // bytes
    private const int Iterations = 600_000; // OWASP recommendation for PBKDF2-HMAC-SHA256

    /// <inheritdoc/>
    public byte[] Encrypt(byte[] data, string password)
    {
        byte[] salt = new byte[SaltSize];
        RandomNumberGenerator.Fill(salt);

        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        byte[] key = pbkdf2.GetBytes(KeySizeBytes);

        byte[] nonce = new byte[NonceSize];
        RandomNumberGenerator.Fill(nonce);

        byte[] tag = new byte[TagSize];
        byte[] ciphertext = new byte[data.Length];

        using var aesGcm = new AesGcm(key, TagSize);
        aesGcm.Encrypt(nonce, data, ciphertext, tag);

        // Result: [Salt (16)] [Nonce (12)] [Tag (16)] [Ciphertext (data.Length)]
        byte[] result = new byte[SaltSize + NonceSize + TagSize + ciphertext.Length];
        Buffer.BlockCopy(salt, 0, result, 0, SaltSize);
        Buffer.BlockCopy(nonce, 0, result, SaltSize, NonceSize);
        Buffer.BlockCopy(tag, 0, result, SaltSize + NonceSize, TagSize);
        Buffer.BlockCopy(ciphertext, 0, result, SaltSize + NonceSize + TagSize, ciphertext.Length);

        return result;
    }

    /// <inheritdoc/>
    public byte[] Decrypt(byte[] data, string password)
    {
        if (data.Length < SaltSize + NonceSize + TagSize)
            throw new CryptographicException("Invalid backup file format or data too short.");

        byte[] salt = new byte[SaltSize];
        byte[] nonce = new byte[NonceSize];
        byte[] tag = new byte[TagSize];
        byte[] ciphertext = new byte[data.Length - SaltSize - NonceSize - TagSize];

        Buffer.BlockCopy(data, 0, salt, 0, SaltSize);
        Buffer.BlockCopy(data, SaltSize, nonce, 0, NonceSize);
        Buffer.BlockCopy(data, SaltSize + NonceSize, tag, 0, TagSize);
        Buffer.BlockCopy(data, SaltSize + NonceSize + TagSize, ciphertext, 0, ciphertext.Length);

        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        byte[] key = pbkdf2.GetBytes(KeySizeBytes);

        byte[] plaintext = new byte[ciphertext.Length];

        using var aesGcm = new AesGcm(key, TagSize);
        aesGcm.Decrypt(nonce, ciphertext, tag, plaintext);

        return plaintext;
    }
}
