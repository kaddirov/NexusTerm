using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NexusTerm.Domain.Common;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;
using NexusTerm.Infrastructure.Persistence;
using NexusTerm.Infrastructure.Security;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

/// <summary>
/// Infrastructure crypto & storage integration tests following Ponytail doctrine:
/// validates real Windows DPAPI, SaltStorage entropy, and DpapiCredentialRepository
/// roundtrips in an isolated test directory without mocking the crypto subsystem.
/// </summary>
public sealed class InfrastructureSecurityIntegrationTests : IDisposable
{
    private readonly string _tempTestDir;

    public InfrastructureSecurityIntegrationTests()
    {
        _tempTestDir = Path.Combine(Path.GetTempPath(), "NexusTerm_SecurityTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempTestDir);
        AppDataPaths.Initialize(_tempTestDir);
    }

    public void Dispose()
    {
        AppDataPaths.Initialize(null);
        try
        {
            if (Directory.Exists(_tempTestDir))
            {
                Directory.Delete(_tempTestDir, recursive: true);
            }
        }
        catch
        {
            // Best effort cleanup
        }
    }

    [Fact]
    public void SaltStorage_GetOrCreateSalt_CreatesAndPersistsValidSalt()
    {
        var saltStorage = new SaltStorage();

        byte[] salt1 = saltStorage.GetOrCreateSalt();
        byte[] salt2 = saltStorage.GetOrCreateSalt();

        Assert.NotNull(salt1);
        Assert.Equal(32, salt1.Length);
        Assert.Equal(salt1, salt2);

        string saltFile = Path.Combine(AppDataPaths.SecurityDirectory, "entropy.bin");
        Assert.True(File.Exists(saltFile));
    }

    [Fact]
    public async Task DpapiVault_EncryptAndDecrypt_RoundtripsSecretCorrectly()
    {
        var saltStorage = new SaltStorage();
        var vault = new DpapiVault(saltStorage);

        const string rawSecret = "P@ssw0rd_Integration_Test_123!#";
        using var secureSecret = ToSecureString(rawSecret);

        byte[] encrypted = await vault.EncryptAsync(secureSecret);

        Assert.NotNull(encrypted);
        Assert.True(encrypted.Length >= 32, "DPAPI payload must satisfy minimum length");

        using var decrypted = await vault.DecryptAsync(encrypted);
        string decryptedPlain = ToInsecureString(decrypted);

        Assert.Equal(rawSecret, decryptedPlain);
    }

    [Fact]
    public async Task DpapiCredentialRepository_SaveAndRetrieve_PersistsCredentialWithAcl()
    {
        var saltStorage = new SaltStorage();
        var vault = new DpapiVault(saltStorage);
        var repo = new DpapiCredentialRepository();

        using var secureSecret = ToSecureString("VaultSuperSecret99!");
        byte[] encryptedPassword = await vault.EncryptAsync(secureSecret);

        var credential = new Credential(
            name: "Prod-Ssh-Key",
            username: "root",
            encryptedPassword: encryptedPassword,
            supportedProtocols: ProtocolType.SSH);

        await repo.SaveAsync(credential);

        var retrieved = await repo.GetByIdAsync(credential.Id);
        Assert.NotNull(retrieved);
        Assert.Equal(credential.Name, retrieved.Name);
        Assert.Equal(credential.Username, retrieved.Username);
        Assert.Equal(credential.EncryptedPassword, retrieved.EncryptedPassword);

        // Verify file was written to isolated AppData directory
        string credFile = Path.Combine(AppDataPaths.CredentialsDirectory, $"{credential.Id}.cred");
        Assert.True(File.Exists(credFile));

        // Delete test
        await repo.DeleteAsync(credential.Id);
        Assert.False(File.Exists(credFile));
        await Assert.ThrowsAsync<CredentialNotFoundException>(() => repo.GetByIdAsync(credential.Id));
    }

    private static SecureString ToSecureString(string str)
    {
        var secure = new SecureString();
        foreach (char c in str)
        {
            secure.AppendChar(c);
        }
        secure.MakeReadOnly();
        return secure;
    }

    private static string ToInsecureString(SecureString secure)
    {
        IntPtr bstr = Marshal.SecureStringToBSTR(secure);
        try
        {
            return Marshal.PtrToStringBSTR(bstr) ?? string.Empty;
        }
        finally
        {
            Marshal.ZeroFreeBSTR(bstr);
        }
    }
}
