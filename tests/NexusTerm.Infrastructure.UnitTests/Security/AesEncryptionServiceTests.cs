using System.Security.Cryptography;
using System.Text;
using NexusTerm.Infrastructure.Security;
using Xunit;

namespace NexusTerm.Infrastructure.UnitTests.Security;

public sealed class AesEncryptionServiceTests
{
    private readonly AesEncryptionService _sut = new();

    [Fact]
    public void EncryptThenDecrypt_RoundTrip_ReturnsOriginalPlaintext()
    {
        byte[] plaintext = Encoding.UTF8.GetBytes("NexusTerm secret backup payload");
        const string password = "Strong!Password#2026";

        byte[] encrypted = _sut.Encrypt(plaintext, password);
        byte[] decrypted = _sut.Decrypt(encrypted, password);

        Assert.Equal(plaintext, decrypted);
        Assert.NotEqual(plaintext, encrypted);
    }

    [Fact]
    public void Decrypt_WithWrongPassword_ThrowsCryptographicException()
    {
        byte[] plaintext = Encoding.UTF8.GetBytes("Sensitive config");
        byte[] encrypted = _sut.Encrypt(plaintext, "CorrectPassword");

        Assert.ThrowsAny<CryptographicException>(() => _sut.Decrypt(encrypted, "WrongPassword"));
    }

    [Fact]
    public void Decrypt_WithTamperedCiphertext_ThrowsCryptographicException()
    {
        byte[] plaintext = Encoding.UTF8.GetBytes("Sensitive config");
        byte[] encrypted = _sut.Encrypt(plaintext, "CorrectPassword");
        encrypted[^1] ^= 0xFF;

        Assert.ThrowsAny<CryptographicException>(() => _sut.Decrypt(encrypted, "CorrectPassword"));
    }

    [Fact]
    public void Decrypt_WithTruncatedData_ThrowsCryptographicException()
    {
        byte[] shortData = new byte[10];

        Assert.Throws<CryptographicException>(() => _sut.Decrypt(shortData, "AnyPassword"));
    }
}
