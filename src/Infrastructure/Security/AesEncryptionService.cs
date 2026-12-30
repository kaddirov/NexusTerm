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
    private const byte FormatVersion = 1;
    private const int HeaderSize = 4 + 1 + 4; // "NXTM" + version + uint32 iterations
    private static readonly byte[] MagicHeader = "NXTM"u8.ToArray();

    /// <inheritdoc/>
    public byte[] Encrypt(byte[] data, string password)
    {
        byte[] salt = new byte[SaltSize];
        RandomNumberGenerator.Fill(salt);

        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        byte[] key = pbkdf2.GetBytes(KeySizeBytes);
        try
        {
            byte[] nonce = new byte[NonceSize];
            RandomNumberGenerator.Fill(nonce);

            byte[] tag = new byte[TagSize];
            byte[] ciphertext = new byte[data.Length];

            using var aesGcm = new AesGcm(key, TagSize);
            aesGcm.Encrypt(nonce, data, ciphertext, tag);

            // Result: [Magic (4)] [Version (1)] [Iterations (4)] [Salt (16)] [Nonce (12)] [Tag (16)] [Ciphertext]
            byte[] result = new byte[HeaderSize + SaltSize + NonceSize + TagSize + ciphertext.Length];
            Buffer.BlockCopy(MagicHeader, 0, result, 0, MagicHeader.Length);
            result[4] = FormatVersion;
            BitConverter.TryWriteBytes(result.AsSpan(5, 4), Iterations);
            Buffer.BlockCopy(salt, 0, result, HeaderSize, SaltSize);
            Buffer.BlockCopy(nonce, 0, result, HeaderSize + SaltSize, NonceSize);
            Buffer.BlockCopy(tag, 0, result, HeaderSize + SaltSize + NonceSize, TagSize);
            Buffer.BlockCopy(ciphertext, 0, result, HeaderSize + SaltSize + NonceSize + TagSize, ciphertext.Length);

            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <inheritdoc/>
    public byte[] Decrypt(byte[] data, string password)
    {
        int offset = 0;
        int iterations = Iterations;

        if (data.Length >= HeaderSize + SaltSize + NonceSize + TagSize &&
            data.AsSpan(0, MagicHeader.Length).SequenceEqual(MagicHeader))
        {
            byte version = data[4];
            if (version != FormatVersion)
            {
                throw new CryptographicException($"Unsupported backup format version: {version}.");
            }

            iterations = BitConverter.ToInt32(data, 5);
            if (iterations < 10_000 || iterations > 5_000_000)
            {
                throw new CryptographicException("Invalid backup key derivation iteration count.");
            }

            offset = HeaderSize;
        }
        else if (data.Length < SaltSize + NonceSize + TagSize)
        {
            throw new CryptographicException("Invalid backup file format or data too short.");
        }

        byte[] salt = new byte[SaltSize];
        byte[] nonce = new byte[NonceSize];
        byte[] tag = new byte[TagSize];
        byte[] ciphertext = new byte[data.Length - offset - SaltSize - NonceSize - TagSize];

        Buffer.BlockCopy(data, offset, salt, 0, SaltSize);
        Buffer.BlockCopy(data, offset + SaltSize, nonce, 0, NonceSize);
        Buffer.BlockCopy(data, offset + SaltSize + NonceSize, tag, 0, TagSize);
        Buffer.BlockCopy(data, offset + SaltSize + NonceSize + TagSize, ciphertext, 0, ciphertext.Length);

        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256);
        byte[] key = pbkdf2.GetBytes(KeySizeBytes);
        try
        {
            byte[] plaintext = new byte[ciphertext.Length];

            using var aesGcm = new AesGcm(key, TagSize);
            aesGcm.Decrypt(nonce, ciphertext, tag, plaintext);

            return plaintext;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
