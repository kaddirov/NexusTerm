using System.Text;
using NexusTerm.Infrastructure.Security;
using Xunit;

namespace NexusTerm.Infrastructure.UnitTests.Security;

public sealed class MasterPasswordServiceTests
{
    [Fact]
    public void UnconfiguredService_IsUnlockedAndPassesThrough()
    {
        var sut = new MasterPasswordService(new AesEncryptionService());
        byte[] data = Encoding.UTF8.GetBytes("payload");

        Assert.False(sut.IsConfigured);
        Assert.True(sut.IsUnlocked);
        Assert.Equal(data, sut.Protect(data));
        Assert.Equal(data, sut.Unprotect(data));
    }

    [Fact]
    public void ConfigureLockUnlock_RoundTrip_ProtectsAndUnprotectsData()
    {
        var aes = new AesEncryptionService();
        var sut = new MasterPasswordService(aes);
        sut.Configure("Master!Pass2026");

        Assert.True(sut.IsConfigured);
        Assert.True(sut.IsUnlocked);

        byte[] data = Encoding.UTF8.GetBytes("secret-key");
        byte[] protectedData = sut.Protect(data);
        Assert.NotEqual(data, protectedData);

        sut.Lock();
        Assert.False(sut.IsUnlocked);
        Assert.Throws<InvalidOperationException>(() => sut.Unprotect(protectedData));

        Assert.False(sut.Unlock("WrongPassword"));
        Assert.False(sut.IsUnlocked);

        Assert.True(sut.Unlock("Master!Pass2026"));
        Assert.True(sut.IsUnlocked);
        Assert.Equal(data, sut.Unprotect(protectedData));
    }
}
