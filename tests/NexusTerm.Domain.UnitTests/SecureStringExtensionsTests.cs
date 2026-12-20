using System;
using System.Security;
using System.Text;
using NexusTerm.Domain.Security;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class SecureStringExtensionsTests
{
    [Fact]
    public void UseAsCharArray_ProvidesDecryptedChars_AndZerosMemoryAfterAction()
    {
        // Arrange
        using var secure = new SecureString();
        foreach (char c in "SuperSecretPassword123!")
        {
            secure.AppendChar(c);
        }
        secure.MakeReadOnly();

        char[]? capturedArrayRef = null;
        string? extracted = null;

        // Act
        secure.UseAsCharArray(chars =>
        {
            capturedArrayRef = chars;
            extracted = new string(chars);
        });

        // Assert
        Assert.Equal("SuperSecretPassword123!", extracted);
        Assert.NotNull(capturedArrayRef);
        // Verify buffer was zeroed in finally block
        Assert.All(capturedArrayRef, c => Assert.Equal('\0', c));
    }

    [Fact]
    public void UseAsUtf8Bytes_ProvidesDecryptedUtf8Bytes_AndZerosMemoryAfterFunc()
    {
        // Arrange
        using var secure = new SecureString();
        foreach (char c in "P@ssw0rd™")
        {
            secure.AppendChar(c);
        }
        secure.MakeReadOnly();

        byte[]? capturedBytesRef = null;
        string? decoded = null;

        // Act
        decoded = secure.UseAsUtf8Bytes(bytes =>
        {
            capturedBytesRef = bytes;
            return Encoding.UTF8.GetString(bytes);
        });

        // Assert
        Assert.Equal("P@ssw0rd™", decoded);
        Assert.NotNull(capturedBytesRef);
        // Verify buffer was zeroed in finally block
        Assert.All(capturedBytesRef, b => Assert.Equal(0, b));
    }

    [Fact]
    public void ToNormalString_WithNull_ReturnsEmptyString()
    {
        SecureString? sec = null;
        Assert.Equal(string.Empty, sec!.ToNormalString());
    }
}
