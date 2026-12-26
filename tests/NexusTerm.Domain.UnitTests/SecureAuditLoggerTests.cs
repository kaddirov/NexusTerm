using System;
using System.Text.Json;
using NexusTerm.Infrastructure.Logging;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class SecureAuditLoggerTests
{
    [Fact]
    public void ComputeHmac_WithValidEntry_GeneratesConsistentSignature()
    {
        // Arrange
        byte[] key = new byte[32];
        Array.Fill(key, (byte)0x42);

        var entry = new SecureAuditLogger.AuditLogEntry
        {
            Timestamp = new DateTime(2026, 1, 15, 10, 30, 0, DateTimeKind.Utc),
            EventType = "CredentialAccess",
            CredentialId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            CredentialName = "Production Server",
            Action = "DecryptPassword",
            UserSid = "S-1-5-21-0000000000-0000000000-0000000000-1001",
            MachineName = "DESKTOP-TEST"
        };

        // Act
        string hmac1 = SecureAuditLogger.ComputeHmac(entry, key);
        string hmac2 = SecureAuditLogger.ComputeHmac(entry, key);

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(hmac1));
        Assert.Equal(hmac1, hmac2);
    }

    [Fact]
    public void VerifyEntryIntegrity_ValidSignedPayload_ReturnsTrue()
    {
        // Arrange
        byte[] key = new byte[32];
        Array.Fill(key, (byte)0x99);

        var entry = new SecureAuditLogger.AuditLogEntry
        {
            Timestamp = DateTime.UtcNow,
            EventType = "ConnectionAttempt",
            CredentialId = Guid.NewGuid(),
            Protocol = "SSH",
            Hostname = "192.168.1.50",
            Success = true,
            UserSid = "S-1-5-21-000",
            MachineName = "TEST-PC"
        };
        entry.HmacSignature = SecureAuditLogger.ComputeHmac(entry, key);
        string json = JsonSerializer.Serialize(entry);

        // Act
        bool isValid = SecureAuditLogger.VerifyEntryIntegrity(json, key);

        // Assert
        Assert.True(isValid);
    }

    [Fact]
    public void VerifyEntryIntegrity_TamperedPayload_ReturnsFalse()
    {
        // Arrange
        byte[] key = new byte[32];
        Array.Fill(key, (byte)0x99);

        var entry = new SecureAuditLogger.AuditLogEntry
        {
            Timestamp = DateTime.UtcNow,
            EventType = "ConnectionAttempt",
            CredentialId = Guid.NewGuid(),
            Protocol = "SSH",
            Hostname = "192.168.1.50",
            Success = true,
            UserSid = "S-1-5-21-000",
            MachineName = "TEST-PC"
        };
        entry.HmacSignature = SecureAuditLogger.ComputeHmac(entry, key);

        // Tamper with payload (e.g. attacker alters Success or Hostname)
        entry.Hostname = "192.168.1.99";
        string tamperedJson = JsonSerializer.Serialize(entry);

        // Act
        bool isValid = SecureAuditLogger.VerifyEntryIntegrity(tamperedJson, key);

        // Assert
        Assert.False(isValid);
    }

    [Fact]
    public void VerifyEntryIntegrity_TamperedSignature_ReturnsFalse()
    {
        // Arrange
        byte[] key = new byte[32];
        Array.Fill(key, (byte)0x99);

        var entry = new SecureAuditLogger.AuditLogEntry
        {
            Timestamp = DateTime.UtcNow,
            EventType = "PasswordDecryption",
            CredentialId = Guid.NewGuid(),
            UserSid = "S-1-5-21-000",
            MachineName = "TEST-PC",
            HmacSignature = "invalid_fake_hmac_signature"
        };
        string json = JsonSerializer.Serialize(entry);

        // Act
        bool isValid = SecureAuditLogger.VerifyEntryIntegrity(json, key);

        // Assert
        Assert.False(isValid);
    }

    [Fact]
    public void DeriveHmacKey_WithSameSalt_ProducesConsistentKey()
    {
        // Arrange
        byte[] salt = new byte[32];
        Array.Fill(salt, (byte)0x11);

        // Act
        byte[] key1 = SecureAuditLogger.DeriveHmacKey(salt);
        byte[] key2 = SecureAuditLogger.DeriveHmacKey(salt);

        // Assert
        Assert.Equal(32, key1.Length);
        Assert.Equal(key1, key2);
        Assert.NotEqual(salt, key1); // derived key differs from master salt
    }

    [Fact]
    public void DeriveHmacKey_WithDifferentSalts_ProducesDifferentKeys()
    {
        // Arrange
        byte[] saltA = new byte[32];
        Array.Fill(saltA, (byte)0xAA);
        byte[] saltB = new byte[32];
        Array.Fill(saltB, (byte)0xBB);

        // Act
        byte[] keyA = SecureAuditLogger.DeriveHmacKey(saltA);
        byte[] keyB = SecureAuditLogger.DeriveHmacKey(saltB);

        // Assert
        Assert.NotEqual(keyA, keyB);
    }

    [Fact]
    public void ComputeHmac_WithDerivedKey_DiffersFromRawSaltKey()
    {
        // Key separation guarantee: signing with the derived key must produce
        // a different signature than signing with the raw master salt.
        // Arrange
        byte[] salt = new byte[32];
        Array.Fill(salt, (byte)0x42);
        var entry = new SecureAuditLogger.AuditLogEntry
        {
            Timestamp = DateTime.UtcNow,
            EventType = "CredentialAccess",
            CredentialId = Guid.NewGuid(),
            Action = "Read",
            UserSid = "S-1-5-21-000",
            MachineName = "TEST-PC"
        };

        // Act
        string withDerivedKey = SecureAuditLogger.ComputeHmac(entry, SecureAuditLogger.DeriveHmacKey(salt));
        string withRawSalt = SecureAuditLogger.ComputeHmac(entry, salt);

        // Assert
        Assert.NotEqual(withDerivedKey, withRawSalt);
    }
}
