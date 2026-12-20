using System.Security;
using System.Security.Cryptography;
using NexusTerm.Domain.Security;
using NexusTerm.Infrastructure.Security;
using Xunit;

namespace NexusTerm.Infrastructure.UnitTests.Security;

public sealed class DpapiVaultTests
{
    [Fact]
    public async Task EncryptThenDecryptAsync_RoundTrip_ReturnsOriginalSecret()
    {
        var saltStorage = new SaltStorage();
        var sut = new DpapiVault(saltStorage);

        using var secret = new SecureString();
        foreach (char c in "MyS3cr3tP@ss!")
        {
            secret.AppendChar(c);
        }
        secret.MakeReadOnly();

        byte[] encrypted = await sut.EncryptAsync(secret);
        using SecureString decrypted = await sut.DecryptAsync(encrypted);

        Assert.Equal("MyS3cr3tP@ss!", decrypted.ToNormalString());
    }

    [Fact]
    public async Task DecryptAsync_WithCorruptedData_ThrowsCryptographicException()
    {
        var saltStorage = new SaltStorage();
        var sut = new DpapiVault(saltStorage);
        byte[] invalid = [1, 2, 3, 4, 5, 6, 7, 8];

        await Assert.ThrowsAnyAsync<CryptographicException>(() => sut.DecryptAsync(invalid));
    }
}
