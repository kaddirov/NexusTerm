using System.Security.Cryptography;
using System.Text;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Infrastructure.Security;

/// <summary>
/// Implements optional master password protection using AES-GCM.
/// </summary>
public sealed class MasterPasswordService : IMasterPasswordService
{
    private static readonly byte[] VerificationMarker = Encoding.UTF8.GetBytes("NEXUSTERM_MASTER_KEY_OK");
    private readonly IAesEncryptionService _aes;
    private byte[]? _verificationToken;
    private string? _activePassword;

    /// <summary>
    /// Initializes a new instance of <see cref="MasterPasswordService"/>.
    /// </summary>
    public MasterPasswordService(IAesEncryptionService aes, byte[]? existingVerificationToken = null)
    {
        _aes = aes ?? throw new ArgumentNullException(nameof(aes));
        _verificationToken = existingVerificationToken;
    }

    /// <inheritdoc/>
    public bool IsConfigured => _verificationToken is { Length: > 0 };

    /// <inheritdoc/>
    public bool IsUnlocked => !IsConfigured || _activePassword != null;

    /// <summary>
    /// Returns the encrypted verification token for persistence.
    /// </summary>
    public byte[]? GetVerificationToken() => _verificationToken;

    /// <inheritdoc/>
    public void Configure(string masterPassword)
    {
        if (string.IsNullOrWhiteSpace(masterPassword))
            throw new ArgumentException("Master password cannot be empty.", nameof(masterPassword));

        _verificationToken = _aes.Encrypt(VerificationMarker, masterPassword);
        _activePassword = masterPassword;
    }

    /// <inheritdoc/>
    public bool Unlock(string masterPassword)
    {
        if (!IsConfigured)
            return true;

        if (string.IsNullOrEmpty(masterPassword))
            return false;

        try
        {
            byte[] decrypted = _aes.Decrypt(_verificationToken!, masterPassword);
            if (!CryptographicOperations.FixedTimeEquals(decrypted, VerificationMarker))
                return false;

            _activePassword = masterPassword;
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public void Lock()
    {
        _activePassword = null;
    }

    /// <inheritdoc/>
    public byte[] Protect(byte[] plaintext)
    {
        if (!IsConfigured)
            return plaintext;

        if (_activePassword == null)
            throw new InvalidOperationException("Vault is locked. Unlock with the master password first.");

        return _aes.Encrypt(plaintext, _activePassword);
    }

    /// <inheritdoc/>
    public byte[] Unprotect(byte[] protectedData)
    {
        if (!IsConfigured)
            return protectedData;

        if (_activePassword == null)
            throw new InvalidOperationException("Vault is locked. Unlock with the master password first.");

        return _aes.Decrypt(protectedData, _activePassword);
    }
}
