// =====================================================================
// NexusTerm - Unit Tests for Domain Layer
// =====================================================================
// File: CredentialTests.cs
// Responsibility: xUnit test suite for Credential domain model
// =====================================================================

using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

/// <summary>
/// Unit tests for the <see cref="Credential"/> domain model.
/// </summary>
public sealed class CredentialTests
{
    // ─────────────────────────────────────────────────────────────────
    // Test Data Helpers
    // ─────────────────────────────────────────────────────────────────
    
    private static byte[] CreateValidEncryptedPassword()
    {
        // Simulate DPAPI-encrypted password (minimum 32 bytes)
        return new byte[64];
    }
    
    // ─────────────────────────────────────────────────────────────────
    // Constructor Validation Tests
    // ─────────────────────────────────────────────────────────────────
    
    [Fact]
    public void Constructor_WithValidParameters_CreatesCredential()
    {
        // Arrange
        const string name = "Test Server";
        const string username = "admin";
        var encryptedPassword = CreateValidEncryptedPassword();
        const ProtocolType protocols = ProtocolType.SSH;
        
        // Act
        var credential = new Credential(name, username, encryptedPassword, protocols);
        
        // Assert
        Assert.NotEqual(Guid.Empty, credential.Id);
        Assert.Equal(name, credential.Name);
        Assert.Equal(username, credential.Username);
        Assert.Equal(encryptedPassword, credential.EncryptedPassword);
        Assert.Equal(protocols, credential.SupportedProtocols);
        Assert.True(credential.CreatedAt <= DateTime.UtcNow);
        Assert.Null(credential.LastUsedAt);
    }

    [Fact]
    public void EncryptedPassword_IsDefensivelyCloned_ToPreventExternalMutation()
    {
        // Arrange
        var originalBytes = CreateValidEncryptedPassword();
        originalBytes[0] = 0xAA;
        var credential = new Credential("Server", "user", originalBytes, ProtocolType.SSH);

        // Act - Modify input array after construction
        Array.Fill<byte>(originalBytes, 0xFF);

        // Assert - Internal state unchanged
        Assert.Equal(0xAA, credential.EncryptedPassword[0]);

        // Act - Modify returned array
        var returnedBytes = credential.EncryptedPassword;
        Array.Fill<byte>(returnedBytes, 0x00);

        // Assert - Internal state still unchanged on subsequent calls
        Assert.Equal(0xAA, credential.EncryptedPassword[0]);
    }
    
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WithInvalidName_ThrowsException(string? invalidName)
    {
        // Arrange
        var encryptedPassword = CreateValidEncryptedPassword();
        
        // Act & Assert
        var exception = Assert.Throws<InvalidCredentialException>(() =>
            new Credential(invalidName!, "user", encryptedPassword, ProtocolType.SSH));
        
        Assert.Equal("name", exception.PropertyName);
    }
    
    [Fact]
    public void Constructor_WithNameTooLong_ThrowsException()
    {
        // Arrange
        string longName = new string('A', 257); // Exceeds 256 character limit
        var encryptedPassword = CreateValidEncryptedPassword();
        
        // Act & Assert
        var exception = Assert.Throws<InvalidCredentialException>(() =>
            new Credential(longName, "user", encryptedPassword, ProtocolType.SSH));
        
        Assert.Contains("256", exception.Message);
    }
    
    [Theory]
    [InlineData("Name@WithInvalid")]  // @ not allowed in name
    [InlineData("Name#WithHash")]     // # not allowed
    [InlineData("Name<Script>")]      // < > not allowed
    public void Constructor_WithInvalidNameCharacters_ThrowsException(string invalidName)
    {
        // Arrange
        var encryptedPassword = CreateValidEncryptedPassword();
        
        // Act & Assert
        Assert.Throws<InvalidCredentialException>(() =>
            new Credential(invalidName, "user", encryptedPassword, ProtocolType.SSH));
    }
    
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WithInvalidUsername_ThrowsException(string? invalidUsername)
    {
        // Arrange
        var encryptedPassword = CreateValidEncryptedPassword();
        
        // Act & Assert
        var exception = Assert.Throws<InvalidCredentialException>(() =>
            new Credential("Name", invalidUsername!, encryptedPassword, ProtocolType.SSH));
        
        Assert.Equal("username", exception.PropertyName);
    }
    
    [Fact]
    public void Constructor_WithUsernameTooLong_ThrowsException()
    {
        // Arrange
        string longUsername = new string('A', 129); // Exceeds 128 character limit
        var encryptedPassword = CreateValidEncryptedPassword();
        
        // Act & Assert
        var exception = Assert.Throws<InvalidCredentialException>(() =>
            new Credential("Name", longUsername, encryptedPassword, ProtocolType.SSH));
        
        Assert.Contains("128", exception.Message);
    }
    
    [Theory]
    [InlineData("user@domain.com")]    // Valid - common email format
    [InlineData("admin")]               // Valid - simple username
    [InlineData("user.name")]           // Valid - dot separator
    [InlineData("user-name")]           // Valid - dash separator
    [InlineData("user_name")]           // Valid - underscore separator
    [InlineData("user123")]             // Valid - alphanumeric
    public void Constructor_WithValidUsernames_CreatesCredential(string validUsername)
    {
        // Arrange
        var encryptedPassword = CreateValidEncryptedPassword();
        
        // Act
        var credential = new Credential("Name", validUsername, encryptedPassword, ProtocolType.SSH);
        
        // Assert
        Assert.Equal(validUsername, credential.Username);
    }
    
    [Fact]
    public void Constructor_WithNullPassword_ThrowsException()
    {
        // Act & Assert
        var exception = Assert.Throws<InvalidCredentialException>(() =>
            new Credential("Name", "user", null!, ProtocolType.SSH));
        
        Assert.Equal("encryptedPassword", exception.PropertyName);
    }
    
    [Fact]
    public void Constructor_WithEmptyPassword_ThrowsException()
    {
        // Act & Assert
        var exception = Assert.Throws<InvalidCredentialException>(() =>
            new Credential("Name", "user", Array.Empty<byte>(), ProtocolType.SSH));
        
        Assert.Equal("encryptedPassword", exception.PropertyName);
    }
    
    [Fact]
    public void Constructor_WithPasswordTooShort_ThrowsException()
    {
        // Arrange - Less than 32 bytes (minimum DPAPI overhead)
        var shortPassword = new byte[16];
        
        // Act & Assert
        var exception = Assert.Throws<InvalidCredentialException>(() =>
            new Credential("Name", "user", shortPassword, ProtocolType.SSH));
        
        Assert.Contains("32", exception.Message);
    }
    
    [Fact]
    public void Constructor_WithNoProtocols_ThrowsException()
    {
        // Arrange
        var encryptedPassword = CreateValidEncryptedPassword();
        
        // Act & Assert
        var exception = Assert.Throws<InvalidCredentialException>(() =>
            new Credential("Name", "user", encryptedPassword, ProtocolType.None));
        
        Assert.Equal("supportedProtocols", exception.PropertyName);
    }
    
    // ─────────────────────────────────────────────────────────────────
    // Business Logic Method Tests
    // ─────────────────────────────────────────────────────────────────
    
    [Fact]
    public void SetName_WithValidName_ReturnsNewInstance()
    {
        // Arrange
        var original = new Credential("Old Name", "user", CreateValidEncryptedPassword(), ProtocolType.SSH);
        const string newName = "New Name";
        
        // Act
        var updated = original.SetName(newName);
        
        // Assert
        Assert.NotSame(original, updated); // Different instances
        Assert.Equal("Old Name", original.Name); // Original unchanged
        Assert.Equal(newName, updated.Name); // New instance updated
        Assert.Equal(original.Id, updated.Id); // ID preserved
        Assert.Equal(original.Username, updated.Username); // Other properties preserved
    }
    
    [Fact]
    public void SetName_WithInvalidName_ThrowsException()
    {
        // Arrange
        var credential = new Credential("Name", "user", CreateValidEncryptedPassword(), ProtocolType.SSH);
        
        // Act & Assert
        Assert.Throws<InvalidCredentialException>(() => credential.SetName(""));
    }
    
    [Fact]
    public void ChangePassword_WithValidPassword_ReturnsNewInstance()
    {
        // Arrange
        var originalPassword = CreateValidEncryptedPassword();
        var newPassword = new byte[64];
        newPassword[0] = 0xFF; // Make it different
        
        var original = new Credential("Name", "user", originalPassword, ProtocolType.SSH);
        
        // Act
        var updated = original.ChangePassword(newPassword);
        
        // Assert
        Assert.NotSame(original, updated);
        Assert.Equal(originalPassword, original.EncryptedPassword); // Original unchanged
        Assert.Equal(newPassword, updated.EncryptedPassword); // New instance updated
        Assert.Equal(original.Id, updated.Id); // ID preserved
    }
    
    [Fact]
    public void MarkAsUsed_SetsLastUsedAtTimestamp()
    {
        // Arrange
        var credential = new Credential("Name", "user", CreateValidEncryptedPassword(), ProtocolType.SSH);
        Assert.Null(credential.LastUsedAt); // Initially null
        
        var beforeMark = DateTime.UtcNow;
        
        // Act
        var used = credential.MarkAsUsed();
        
        var afterMark = DateTime.UtcNow;
        
        // Assert
        Assert.NotNull(used.LastUsedAt);
        Assert.True(used.LastUsedAt >= beforeMark);
        Assert.True(used.LastUsedAt <= afterMark);
        Assert.Null(credential.LastUsedAt); // Original unchanged
    }
    
    [Theory]
    [InlineData(ProtocolType.SSH, true)]
    [InlineData(ProtocolType.RDP, false)]
    public void SupportsProtocol_ReturnsCorrectResult(ProtocolType protocol, bool expected)
    {
        // Arrange
        var credential = new Credential(
            "Name", 
            "user", 
            CreateValidEncryptedPassword(), 
            ProtocolType.SSH);
        
        // Act
        bool actual = credential.SupportsProtocol(protocol);
        
        // Assert
        Assert.Equal(expected, actual);
    }
    
    // ─────────────────────────────────────────────────────────────────
    // Equality Tests
    // ─────────────────────────────────────────────────────────────────
    
    [Fact]
    public void Equals_WithSameId_ReturnsTrue()
    {
        // Arrange
        var id = Guid.NewGuid();
        var credential1 = new Credential("Name1", "user1", CreateValidEncryptedPassword(), ProtocolType.SSH, id: id);
        var credential2 = new Credential("Name2", "user2", CreateValidEncryptedPassword(), ProtocolType.RDP, id: id);
        
        // Act & Assert
        Assert.Equal(credential1, credential2); // Same ID = equal
    }
    
    [Fact]
    public void Equals_WithDifferentId_ReturnsFalse()
    {
        // Arrange
        var credential1 = new Credential("Name", "user", CreateValidEncryptedPassword(), ProtocolType.SSH);
        var credential2 = new Credential("Name", "user", CreateValidEncryptedPassword(), ProtocolType.SSH);
        
        // Act & Assert
        Assert.NotEqual(credential1, credential2); // Different IDs = not equal
    }
    
    [Fact]
    public void GetHashCode_WithSameId_ReturnsSameHash()
    {
        // Arrange
        var id = Guid.NewGuid();
        var credential1 = new Credential("Name1", "user1", CreateValidEncryptedPassword(), ProtocolType.SSH, id: id);
        var credential2 = new Credential("Name2", "user2", CreateValidEncryptedPassword(), ProtocolType.RDP, id: id);
        
        // Act & Assert
        Assert.Equal(credential1.GetHashCode(), credential2.GetHashCode());
    }
    
    [Theory]
    [InlineData(@"..\..\Windows\System32\cmd.exe")]
    [InlineData(@"subdir\..\..\secret.key")]
    [InlineData(@"../id_rsa")]
    public void Constructor_WithRelativePathTraversal_ThrowsInvalidCredentialException(string pathTraversal)
    {
        // Act & Assert
        var ex = Assert.Throws<InvalidCredentialException>(() =>
            new Credential("Server", "user", CreateValidEncryptedPassword(), ProtocolType.SSH, privateKeyPath: pathTraversal));
        
        Assert.Equal("privateKeyPath", ex.PropertyName);
    }

    [Fact]
    public void Constructor_WithValidNormalizedPath_AcceptsKeyPath()
    {
        // Arrange
        string validPath = Path.Combine(Path.GetTempPath(), "id_ed25519");

        // Act
        var credential = new Credential("Server", "user", CreateValidEncryptedPassword(), ProtocolType.SSH, privateKeyPath: validPath);

        // Assert
        Assert.Equal(Path.GetFullPath(validPath), credential.PrivateKeyPath);
    }
}
