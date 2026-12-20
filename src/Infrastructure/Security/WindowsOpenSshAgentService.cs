using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Infrastructure.Security;

/// <summary>
/// Windows OpenSSH Authentication Agent client using the standard named pipe (<c>openssh-ssh-agent</c>).
/// </summary>
public sealed class WindowsOpenSshAgentService : ISshAgentService
{
    private const string PipeName = "openssh-ssh-agent";
    private const byte SshAgentcRequestIdentities = 11;
    private const byte SshAgentIdentitiesAnswer = 12;

    /// <inheritdoc/>
    public bool IsAgentAvailable()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
            pipe.Connect(150);
            return pipe.IsConnected;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<SshAgentIdentity> ListIdentities()
    {
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
        pipe.Connect(500);

        // Request: [uint32 length = 1][byte 11]
        byte[] request = [0, 0, 0, 1, SshAgentcRequestIdentities];
        pipe.Write(request, 0, request.Length);
        pipe.Flush();

        byte[] lenBuf = new byte[4];
        ReadExact(pipe, lenBuf, 4);
        int responseLen = BinaryPrimitives.ReadInt32BigEndian(lenBuf);
        if (responseLen <= 0 || responseLen > 1024 * 1024)
            throw new InvalidDataException($"Invalid SSH agent response length: {responseLen}");

        byte[] payload = new byte[responseLen];
        ReadExact(pipe, payload, responseLen);
        return ParseIdentitiesAnswer(payload);
    }

    /// <summary>
    /// Parses an <c>SSH_AGENT_IDENTITIES_ANSWER</c> payload into a list of identities.
    /// </summary>
    public static IReadOnlyList<SshAgentIdentity> ParseIdentitiesAnswer(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 5 || payload[0] != SshAgentIdentitiesAnswer)
            throw new InvalidDataException("Unexpected SSH agent response type.");

        uint count = BinaryPrimitives.ReadUInt32BigEndian(payload[1..5]);
        int offset = 5;
        var identities = new List<SshAgentIdentity>((int)Math.Min(count, 256));

        for (uint i = 0; i < count; i++)
        {
            byte[] keyBlob = ReadStringBytes(payload, ref offset);
            string comment = Encoding.UTF8.GetString(ReadStringBytes(payload, ref offset));
            string keyType = ExtractKeyType(keyBlob);
            identities.Add(new SshAgentIdentity(keyType, keyBlob, comment));
        }

        return identities;
    }

    private static string ExtractKeyType(ReadOnlySpan<byte> keyBlob)
    {
        if (keyBlob.Length < 4)
            return "unknown";

        int offset = 0;
        byte[] typeBytes = ReadStringBytes(keyBlob, ref offset);
        return Encoding.ASCII.GetString(typeBytes);
    }

    private static byte[] ReadStringBytes(ReadOnlySpan<byte> buffer, ref int offset)
    {
        if (offset + 4 > buffer.Length)
            throw new InvalidDataException("Truncated SSH agent string length.");

        int len = BinaryPrimitives.ReadInt32BigEndian(buffer.Slice(offset, 4));
        offset += 4;
        if (len < 0 || offset + len > buffer.Length)
            throw new InvalidDataException("Truncated SSH agent string payload.");

        byte[] result = buffer.Slice(offset, len).ToArray();
        offset += len;
        return result;
    }

    private static void ReadExact(Stream stream, byte[] buffer, int count)
    {
        int readTotal = 0;
        while (readTotal < count)
        {
            int read = stream.Read(buffer, readTotal, count - readTotal);
            if (read == 0)
                throw new EndOfStreamException("Unexpected end of stream from SSH agent.");
            readTotal += read;
        }
    }
}
