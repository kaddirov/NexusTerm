using System;
using System.Text;
using NexusTerm.Application.DTOs;
using NexusTerm.Infrastructure.Services;
using Xunit;

namespace NexusTerm.Infrastructure.UnitTests.Services;

public sealed class SshNetSftpServiceTests
{
    [Fact]
    public void ValidateTextFileSize_WithinLimit_DoesNotThrow()
    {
        var ex = Record.Exception(() =>
            SshNetSftpService.ValidateTextFileSize(1024, SshNetSftpService.MaxEditableTextFileBytes));

        Assert.Null(ex);
    }

    [Fact]
    public void ValidateTextFileSize_ExceedsLimit_ThrowsInvalidOperationException()
    {
        long oversized = SshNetSftpService.MaxEditableTextFileBytes + 1;

        Assert.Throws<InvalidOperationException>(() =>
            SshNetSftpService.ValidateTextFileSize(oversized, SshNetSftpService.MaxEditableTextFileBytes));
    }

    [Fact]
    public void IsLikelyBinary_PlainText_ReturnsFalse()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("hello world\nline 2\n");

        Assert.False(RemoteTextDocument.IsLikelyBinary(bytes));
    }

    [Fact]
    public void IsLikelyBinary_ContainsNullByteInFirst8KB_ReturnsTrue()
    {
        byte[] bytes = { 0x61, 0x62, 0x00, 0x63 };

        Assert.True(RemoteTextDocument.IsLikelyBinary(bytes));
    }

    [Fact]
    public void IsLikelyBinary_Utf16LeBomWithNullBytes_ReturnsFalse()
    {
        byte[] payload = Encoding.Unicode.GetBytes("hello");
        byte[] bytes = Prepend([0xFF, 0xFE], payload);

        Assert.False(RemoteTextDocument.IsLikelyBinary(bytes));
    }

    [Fact]
    public void IsLikelyBinary_Utf16BeBomWithNullBytes_ReturnsFalse()
    {
        byte[] payload = Encoding.BigEndianUnicode.GetBytes("hello");
        byte[] bytes = Prepend([0xFE, 0xFF], payload);

        Assert.False(RemoteTextDocument.IsLikelyBinary(bytes));
    }

    [Fact]
    public void IsLikelyBinary_NullByteAfterFirst8KB_ReturnsFalse()
    {
        byte[] bytes = new byte[8193];
        Array.Fill(bytes, (byte)'a');
        bytes[8192] = 0x00;

        Assert.False(RemoteTextDocument.IsLikelyBinary(bytes));
    }

    [Fact]
    public void Decode_BinaryBytes_ThrowsInvalidOperationException()
    {
        byte[] bytes = { 0x89, 0x50, 0x4E, 0x47, 0x00, 0x01 };

        Assert.Throws<InvalidOperationException>(() =>
            RemoteTextDocument.Decode(bytes, bytes.Length, DateTime.UnixEpoch));
    }

    [Theory]
    [InlineData("line1\nline2\n", "\n")]
    [InlineData("line1\r\nline2\r\n", "\r\n")]
    [InlineData("line1\rline2\r", "\r")]
    [InlineData("single line", "\n")]
    public void DecodeAndEncode_Utf8NoBom_RoundTripsLineEndings(string content, string expectedLineEnding)
    {
        byte[] raw = Encoding.UTF8.GetBytes(content);
        var timestamp = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        RemoteTextDocument doc = RemoteTextDocument.Decode(raw, raw.Length, timestamp);

        Assert.Equal("utf-8", doc.EncodingName);
        Assert.False(doc.HasBom);
        Assert.Equal(expectedLineEnding, doc.LineEnding);
        Assert.Equal(raw.Length, doc.Length);
        Assert.Equal(timestamp, doc.LastWriteTimeUtc);
        Assert.Equal(content, doc.Content);
        Assert.Equal(raw, RemoteTextDocument.Encode(doc));
    }

    [Fact]
    public void DecodeAndEncode_Utf8BomWithCrlf_RoundTrips()
    {
        const string text = "héllo\r\nworld\r\n";
        byte[] raw = Prepend([0xEF, 0xBB, 0xBF], Encoding.UTF8.GetBytes(text));

        RemoteTextDocument doc = RemoteTextDocument.Decode(raw, raw.Length, DateTime.UnixEpoch);

        Assert.Equal("utf-8", doc.EncodingName);
        Assert.True(doc.HasBom);
        Assert.Equal("\r\n", doc.LineEnding);
        Assert.Equal(text, doc.Content);
        Assert.Equal(raw, RemoteTextDocument.Encode(doc));
    }

    [Fact]
    public void DecodeAndEncode_Utf16LeBomWithLf_RoundTrips()
    {
        const string text = "alpha\nbeta\n";
        byte[] raw = Prepend([0xFF, 0xFE], Encoding.Unicode.GetBytes(text));

        RemoteTextDocument doc = RemoteTextDocument.Decode(raw, raw.Length, DateTime.UnixEpoch);

        Assert.Equal("utf-16", doc.EncodingName);
        Assert.True(doc.HasBom);
        Assert.Equal("\n", doc.LineEnding);
        Assert.Equal(text, doc.Content);
        Assert.Equal(raw, RemoteTextDocument.Encode(doc));
    }

    [Fact]
    public void Encode_NormalizesMixedLineEndingsToTarget()
    {
        var doc = new RemoteTextDocument
        {
            Content = "a\nb\r\nc\rd",
            EncodingName = "utf-8",
            HasBom = false,
            LineEnding = "\r\n"
        };

        byte[] encoded = RemoteTextDocument.Encode(doc);

        Assert.Equal("a\r\nb\r\nc\r\nd", Encoding.UTF8.GetString(encoded));
    }

    [Theory]
    [InlineData("/opt/app/deploy.sh", "bash -n '/opt/app/deploy.sh'")]
    [InlineData("/opt/app/env.bash", "bash -n '/opt/app/env.bash'")]
    [InlineData("/etc/app/config.json", "jq empty '/etc/app/config.json'")]
    [InlineData("/etc/nginx/nginx.conf", "nginx -t")]
    [InlineData("/etc/nginx/sites-enabled/site.conf", "nginx -t")]
    [InlineData("/etc/systemd/system/app.service", "systemd-analyze verify '/etc/systemd/system/app.service'")]
    [InlineData("/etc/systemd/system/app.timer", "systemd-analyze verify '/etc/systemd/system/app.timer'")]
    [InlineData("/etc/systemd/system/app.socket", "systemd-analyze verify '/etc/systemd/system/app.socket'")]
    [InlineData("/srv/docker-compose.yml", "docker compose -f '/srv/docker-compose.yml' config -q")]
    [InlineData("/srv/docker-compose.yaml", "docker compose -f '/srv/docker-compose.yaml' config -q")]
    [InlineData("/srv/compose.yml", "docker compose -f '/srv/compose.yml' config -q")]
    [InlineData("/srv/compose.yaml", "docker compose -f '/srv/compose.yaml' config -q")]
    public void ResolveValidatorCommand_SupportedPaths_ReturnsExpectedCommand(string remotePath, string expectedFragment)
    {
        string? command = SshNetSftpService.ResolveValidatorCommand(remotePath);

        Assert.NotNull(command);
        Assert.Contains(expectedFragment, command, StringComparison.Ordinal);
        Assert.Contains("exit 127", command, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/var/log/syslog")]
    [InlineData("/tmp/notes.txt")]
    [InlineData("/etc/hosts")]
    [InlineData("")]
    public void ResolveValidatorCommand_UnsupportedPaths_ReturnsNull(string remotePath)
    {
        Assert.Null(SshNetSftpService.ResolveValidatorCommand(remotePath));
    }

    [Fact]
    public void ResolveValidatorCommand_EscapesSingleQuotesSafely()
    {
        const string maliciousPath = "/tmp/foo'; rm -rf /; echo '.sh";

        string? command = SshNetSftpService.ResolveValidatorCommand(maliciousPath);

        Assert.NotNull(command);
        Assert.Contains("bash -n '/tmp/foo'\\''; rm -rf /; echo '\\''.sh'", command, StringComparison.Ordinal);
    }

    private static byte[] Prepend(byte[] prefix, byte[] payload)
    {
        byte[] combined = new byte[prefix.Length + payload.Length];
        Buffer.BlockCopy(prefix, 0, combined, 0, prefix.Length);
        Buffer.BlockCopy(payload, 0, combined, prefix.Length, payload.Length);
        return combined;
    }
}
