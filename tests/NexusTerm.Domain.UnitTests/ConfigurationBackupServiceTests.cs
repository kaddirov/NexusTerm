using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using NexusTerm.Application.DTOs.Backup;
using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using NexusTerm.Infrastructure.Security;
using NexusTerm.Infrastructure.Services;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace NexusTerm.Domain.UnitTests;

/// <summary>
/// Exercises ConfigurationBackupService against REAL crypto (AES-256-GCM +
/// PBKDF2) and REAL zip archiving, so a regression in either is actually
/// caught by these tests — unlike the previous identity fakes that made the
/// suite pass even with a broken cipher or archive.
/// </summary>
public sealed class ConfigurationBackupServiceTests
{
    /// <summary>
    /// Deterministic reversible stand-in for the Windows DPAPI vault:
    /// EncryptAsync encodes the SecureString into bytes, DecryptAsync reverses
    /// it. Lets us assert the full password roundtrip through export/import.
    /// </summary>
    private sealed class ReversibleFakeVault : IDpapiVault
    {
        private const int MinLength = 32; // matches Credential.MinEncryptedPasswordLength

        public Task<byte[]> EncryptAsync(SecureString secret)
        {
            IntPtr bstr = System.Runtime.InteropServices.Marshal.SecureStringToBSTR(secret);
            try
            {
                string plain = System.Runtime.InteropServices.Marshal.PtrToStringBSTR(bstr) ?? string.Empty;
                byte[] payload = Encoding.Unicode.GetBytes(plain);
                byte[] result = new byte[Math.Max(MinLength, 8 + payload.Length)];
                // Header: magic "NTX1" + 4-byte payload length
                result[0] = (byte)'N'; result[1] = (byte)'T'; result[2] = (byte)'X'; result[3] = (byte)'1';
                BitConverter.GetBytes(payload.Length).CopyTo(result, 4);
                payload.CopyTo(result, 8);
                return Task.FromResult(result);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ZeroFreeBSTR(bstr);
            }
        }

        public Task<SecureString> DecryptAsync(byte[] encryptedData)
        {
            if (encryptedData.Length < 8 || encryptedData[0] != (byte)'N')
            {
                throw new System.Security.Cryptography.CryptographicException("Invalid fake vault payload.");
            }

            int length = BitConverter.ToInt32(encryptedData, 4);
            string plain = Encoding.Unicode.GetString(encryptedData, 8, length);

            var secure = new SecureString();
            foreach (char c in plain)
            {
                secure.AppendChar(c);
            }

            secure.MakeReadOnly();
            return Task.FromResult(secure);
        }

        /// <summary>Decodes for test assertions only.</summary>
        public static string DecodeForAssert(byte[] encryptedData)
        {
            int length = BitConverter.ToInt32(encryptedData, 4);
            return Encoding.Unicode.GetString(encryptedData, 8, length);
        }
    }

    private sealed class FakeSessionRepository : ISessionRepository
    {
        public List<Session> Sessions { get; } = new();

        public Task<Session?> GetByIdAsync(Guid id)
            => Task.FromResult(Sessions.Find(s => s.Id == id));

        public Task<IEnumerable<Session>> GetAllAsync(bool decryptOptions = true)
            => Task.FromResult<IEnumerable<Session>>(Sessions);

        public Task SaveAsync(Session session)
        {
            Sessions.RemoveAll(s => s.Id == session.Id);
            Sessions.Add(session);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id)
        {
            Sessions.RemoveAll(s => s.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCredentialRepository : ICredentialRepository
    {
        public List<Credential> Credentials { get; } = new();

        public Task<Credential> GetByIdAsync(Guid id)
        {
            var cred = Credentials.Find(c => c.Id == id);
            if (cred == null)
            {
                throw new Exception("Not found");
            }

            return Task.FromResult(cred);
        }

        public Task<IReadOnlyList<Credential>> GetByProtocolAsync(ProtocolType protocol)
            => Task.FromResult<IReadOnlyList<Credential>>(Credentials.FindAll(c => c.SupportedProtocols.HasFlag(protocol)));

        public Task<IReadOnlyList<Credential>> GetAllAsync()
            => Task.FromResult<IReadOnlyList<Credential>>(Credentials);

        public Task<Guid> SaveAsync(Credential credential)
        {
            Credentials.RemoveAll(c => c.Id == credential.Id);
            Credentials.Add(credential);
            return Task.FromResult(credential.Id);
        }

        public Task DeleteAsync(Guid id)
        {
            Credentials.RemoveAll(c => c.Id == id);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string name)
            => Task.FromResult(Credentials.Exists(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
    }

    private sealed class FakeSettingsRepository : ISettingsRepository
    {
        public AppSettings Settings { get; set; } = new();
        public AppSettings LoadSettings() => Settings;
        public void SaveSettings(AppSettings settings) => Settings = settings;
    }

    private static ConfigurationBackupService CreateService(
        FakeSessionRepository sessionRepo,
        FakeCredentialRepository credRepo,
        FakeSettingsRepository settingsRepo)
        => new(
            sessionRepo,
            credRepo,
            settingsRepo,
            new ReversibleFakeVault(),
            new ArchiveService(),          // REAL zip bundling
            new AesEncryptionService(),    // REAL AES-256-GCM + PBKDF2 600k
            NullLogger<ConfigurationBackupService>.Instance);

    [Fact]
    public async Task ExportAndImport_RestoresConfigurationCorrectly()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".ntbx");
        try
        {
            var sessionRepo = new FakeSessionRepository();
            var credRepo = new FakeCredentialRepository();
            var settingsRepo = new FakeSettingsRepository();
            var backupService = CreateService(sessionRepo, credRepo, settingsRepo);

            // Arrange — data to export
            var originalSession = new Session("Test SSH", "127.0.0.1", 22, ProtocolType.SSH,
                iconKey: "user:custom_server", folderPath: "Prod");
            sessionRepo.Sessions.Add(originalSession);

            var vault = new ReversibleFakeVault();
            byte[] encryptedPwd = await vault.EncryptAsync(MakeSecureString("S3cr3t-P@ss"));
            var originalCred = new Credential("Admin User", "admin", encryptedPwd, ProtocolType.SSH,
                iconKey: "user:key_icon");
            credRepo.Credentials.Add(originalCred);

            var originalSettings = settingsRepo.LoadSettings();
            originalSettings.Theme = "Dark";
            originalSettings.ConnectionTimeout = 15;
            originalSettings.Ssh.FontFamily = "Consolas";
            originalSettings.Ssh.KnownHosts["host1:22"] = "AA:BB";

            // Act — export then wipe repositories
            await backupService.ExportAsync(tempFile, "my-secure-password");
            sessionRepo.Sessions.Clear();
            credRepo.Credentials.Clear();

            await backupService.ImportAsync(tempFile, "my-secure-password");

            // Assert — sessions fully restored (incl. custom icon)
            Assert.Single(sessionRepo.Sessions);
            var importedSession = sessionRepo.Sessions[0];
            Assert.Equal("Test SSH", importedSession.Name);
            Assert.Equal("127.0.0.1", importedSession.Host);
            Assert.Equal("Prod", importedSession.FolderPath);
            Assert.Equal("user:custom_server", importedSession.IconKey);

            // Assert — credentials restored with decrypted-in-clear password roundtripping
            Assert.Single(credRepo.Credentials);
            var importedCred = credRepo.Credentials[0];
            Assert.Equal("Admin User", importedCred.Name);
            Assert.Equal("admin", importedCred.Username);
            Assert.Equal("user:key_icon", importedCred.IconKey);
            Assert.Equal("S3cr3t-P@ss", ReversibleFakeVault.DecodeForAssert(importedCred.EncryptedPassword));

            // Assert — settings restored incl. KnownHosts merge
            var importedSettings = settingsRepo.LoadSettings();
            Assert.Equal("Dark", importedSettings.Theme);
            Assert.Equal(15, importedSettings.ConnectionTimeout);
            Assert.Equal("Consolas", importedSettings.Ssh.FontFamily);
            Assert.Equal("AA:BB", importedSettings.Ssh.KnownHosts["host1:22"]);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task Import_WithWrongPassword_ThrowsCryptographicException()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".ntbx");
        try
        {
            var backupService = CreateService(new FakeSessionRepository(), new FakeCredentialRepository(), new FakeSettingsRepository());
            await backupService.ExportAsync(tempFile, "correct-password");

            await Assert.ThrowsAnyAsync<System.Security.Cryptography.CryptographicException>(
                () => backupService.ImportAsync(tempFile, "wrong-password"));
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 3 })]                       // too short
    [InlineData(new byte[] { 0xFF, 0x00, 0xEE, 0xDD, 0xCC })]  // garbage
    public async Task Import_WithCorruptedFile_Throws(byte[] corruptedBytes)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".ntbx");
        try
        {
            await File.WriteAllBytesAsync(tempFile, corruptedBytes);
            var sessionRepo = new FakeSessionRepository();
            var backupService = CreateService(sessionRepo, new FakeCredentialRepository(), new FakeSettingsRepository());

            await Assert.ThrowsAnyAsync<Exception>(
                () => backupService.ImportAsync(tempFile, "any-password"));

            // Nothing was partially restored
            Assert.Empty(sessionRepo.Sessions);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task Export_WithPrivateKey_ImportsRestoredKeyContent()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".ntbx");
        var tempKey = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + "_id_ed25519");
        try
        {
            byte[] keyContent = Encoding.UTF8.GetBytes("-----BEGIN OPENSSH PRIVATE KEY-----\nfake\n-----END OPENSSH PRIVATE KEY-----\n");
            await File.WriteAllBytesAsync(tempKey, keyContent);

            var sessionRepo = new FakeSessionRepository();
            var credRepo = new FakeCredentialRepository();
            var settingsRepo = new FakeSettingsRepository();

            byte[] encryptedPwd = await new ReversibleFakeVault().EncryptAsync(MakeSecureString("pwd"));
            credRepo.Credentials.Add(new Credential("Key User", "deploy", encryptedPwd, ProtocolType.SSH,
                privateKeyPath: tempKey));

            var backupService = CreateService(sessionRepo, credRepo, settingsRepo);
            await backupService.ExportAsync(tempFile, "pw");

            credRepo.Credentials.Clear();
            await backupService.ImportAsync(tempFile, "pw");

            var importedCred = Assert.Single(credRepo.Credentials);
            Assert.False(string.IsNullOrEmpty(importedCred.PrivateKeyPath), "PrivateKeyPath must be restored.");
            Assert.True(File.Exists(importedCred.PrivateKeyPath), "Restored key file must exist on disk.");

            byte[] restored = await File.ReadAllBytesAsync(importedCred.PrivateKeyPath);
            Assert.Equal(keyContent, restored);

            // Cleanup the restored copy written into the user profile
            File.Delete(importedCred.PrivateKeyPath);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }

            if (File.Exists(tempKey))
            {
                File.Delete(tempKey);
            }
        }
    }

    private static SecureString MakeSecureString(string value)
    {
        var secure = new SecureString();
        foreach (char c in value)
        {
            secure.AppendChar(c);
        }

        secure.MakeReadOnly();
        return secure;
    }
}
