using System.Buffers.Binary;
using System.Text;
using NexusTerm.Infrastructure.Security;
using Xunit;

namespace NexusTerm.Infrastructure.UnitTests.Security;

public sealed class WindowsOpenSshAgentServiceTests
{
    [Fact]
    public void ParseIdentitiesAnswer_ValidPayload_ExtractsKeyTypeAndComment()
    {
        byte[] keyTypeBytes = Encoding.ASCII.GetBytes("ssh-ed25519");
        byte[] keyBlob = new byte[4 + keyTypeBytes.Length + 4];
        BinaryPrimitives.WriteInt32BigEndian(keyBlob.AsSpan(0, 4), keyTypeBytes.Length);
        keyTypeBytes.CopyTo(keyBlob, 4);

        byte[] commentBytes = Encoding.UTF8.GetBytes("user@nexusterm");

        using var ms = new MemoryStream();
        ms.WriteByte(12); // SSH_AGENT_IDENTITIES_ANSWER
        byte[] u32 = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(u32, 1);
        ms.Write(u32);

        BinaryPrimitives.WriteInt32BigEndian(u32, keyBlob.Length);
        ms.Write(u32);
        ms.Write(keyBlob);

        BinaryPrimitives.WriteInt32BigEndian(u32, commentBytes.Length);
        ms.Write(u32);
        ms.Write(commentBytes);

        var identities = WindowsOpenSshAgentService.ParseIdentitiesAnswer(ms.ToArray());

        var identity = Assert.Single(identities);
        Assert.Equal("ssh-ed25519", identity.KeyType);
        Assert.Equal("user@nexusterm", identity.Comment);
        Assert.Equal(keyBlob, identity.PublicKeyBlob);
    }

    [Fact]
    public void ParseIdentitiesAnswer_InvalidMessageType_ThrowsInvalidDataException()
    {
        byte[] invalid = [99, 0, 0, 0, 0];

        Assert.Throws<InvalidDataException>(() => WindowsOpenSshAgentService.ParseIdentitiesAnswer(invalid));
    }
}
