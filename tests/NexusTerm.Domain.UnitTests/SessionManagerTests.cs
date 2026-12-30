using System;
using System.Collections.Generic;
using System.Security;
using System.Threading.Tasks;
using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace NexusTerm.Domain.UnitTests;

public sealed class SessionManagerTests
{
    private sealed class FakeVault : IDpapiVault
    {
        public Task<byte[]> EncryptAsync(SecureString secret) => Task.FromResult(new byte[64]);
        public Task<SecureString> DecryptAsync(byte[] encryptedData)
        {
            var sec = new SecureString();
            sec.AppendChar('p');
            sec.AppendChar('a');
            sec.AppendChar('s');
            sec.AppendChar('s');
            sec.MakeReadOnly();
            return Task.FromResult(sec);
        }
    }

    private sealed class FakeCredentialRepository : ICredentialRepository
    {
        public Task<Credential> GetByIdAsync(Guid id)
        {
            return Task.FromResult(new Credential("Test Cred", "admin", new byte[64], ProtocolType.SSH, id: id));
        }
        public Task<IReadOnlyList<Credential>> GetByProtocolAsync(ProtocolType protocol) => Task.FromResult<IReadOnlyList<Credential>>(Array.Empty<Credential>());
        public Task<IReadOnlyList<Credential>> GetAllAsync() => Task.FromResult<IReadOnlyList<Credential>>(Array.Empty<Credential>());
        public Task<Guid> SaveAsync(Credential credential) => Task.FromResult(credential.Id);
        public Task DeleteAsync(Guid id) => Task.CompletedTask;
        public Task<bool> ExistsAsync(string name) => Task.FromResult(false);
    }

    private sealed class FakeSessionHost : ISessionHost
    {
        public int? ProcessId => null;
        public bool IsNativeTerminal => true;
        public object? EmbeddedControl => null;
#pragma warning disable CS0067
        public event Action<string>? SessionTerminated;
        public event Action<string>? DataReceived;
        public event Action<string>? RemoteOsInfoDetected;
#pragma warning restore CS0067
        public void SendInput(string text) { }
        public void Resize(int width, int height) { }
        public void ResizeTerminal(int columns, int rows, int width, int height) { }
        public void Attach(IntPtr parentHandle) { }
        public void Detach() { }
        public void Dispose() { }
    }

    private sealed class FakeSessionHostFactory : ISessionHostFactory
    {
        public Task<ISessionHost> CreateHostAsync(Session session, string username, SecureString password, string? privateKeyPath = null, System.Threading.CancellationToken cancellationToken = default)
        {
            return Task.FromResult<ISessionHost>(new FakeSessionHost());
        }
    }

    private sealed class FakeSecureAuditLogger : ISecureAuditLogger
    {
        public Task LogCredentialAccessAsync(Guid credentialId, string credentialName, string action) => Task.CompletedTask;
        public Task LogConnectionAttemptAsync(Guid credentialId, string protocol, string hostname, bool success) => Task.CompletedTask;
        public Task LogDecryptionAsync(Guid credentialId) => Task.CompletedTask;
    }

    private sealed class FakeSettingsRepository : ISettingsRepository
    {
        public AppSettings LoadSettings() => new AppSettings();
        public void SaveSettings(AppSettings settings) { }
    }

    private sealed class FakeSftpService : ISftpService
    {
        public bool IsConnected => true;
        public string CurrentDirectory => "/";
        public SecureString? ConnectionPassword => null;
        public Task ConnectAsync(string host, int port, string username, SecureString password, string? privateKeyPath = null, TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Disconnect() { }
        public Task<List<Application.DTOs.RemoteFileDto>> ListDirectoryAsync(string path) => Task.FromResult(new List<Application.DTOs.RemoteFileDto>());
        public Task ChangeDirectoryAsync(string path) => Task.CompletedTask;
        public Task DownloadFileAsync(string remotePath, string localPath, Action<ulong>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default, long resumeOffset = 0) => Task.CompletedTask;
        public Task UploadFileAsync(string localPath, string remotePath, Action<ulong>? progressCallback = null, System.Threading.CancellationToken cancellationToken = default, long resumeOffset = 0) => Task.CompletedTask;
        public Task UploadDirectoryAsync(string localPath, string remotePath) => Task.CompletedTask;
        public Task DeleteFileAsync(string remotePath) => Task.CompletedTask;
        public Task CreateEmptyFileAsync(string remotePath, string? sudoPassword = null) => Task.CompletedTask;
        public Task DeleteDirectoryAsync(string remotePath) => Task.CompletedTask;
        public Task CreateDirectoryAsync(string remotePath, string? sudoPassword = null) => Task.CompletedTask;
        public Task RenameAsync(string oldPath, string newPath, string? sudoPassword = null) => Task.CompletedTask;
        public Task<string> ReadTextFileAsync(string remotePath) => Task.FromResult(string.Empty);
        public Task<Application.DTOs.RemoteTextDocument> ReadTextDocumentAsync(string remotePath, System.Threading.CancellationToken cancellationToken = default) => Task.FromResult(new Application.DTOs.RemoteTextDocument());
        public Task<string> ReadTailTextAsync(string remotePath, long maxBytes = 128 * 1024, System.Threading.CancellationToken cancellationToken = default) => Task.FromResult(string.Empty);
        public Task<(bool Success, string Output)?> ValidateRemoteFileAsync(string remotePath, System.Threading.CancellationToken cancellationToken = default) => Task.FromResult<(bool Success, string Output)?>(null);
        public Task WriteTextFileAsync(string remotePath, string content, string? sudoPassword = null) => Task.CompletedTask;
        public Task WriteTextDocumentAsync(string remotePath, Application.DTOs.RemoteTextDocument document, string? sudoPassword = null, bool atomic = true, bool createBackup = false, System.Threading.CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<List<Application.DTOs.RemoteFileDto>> SearchFilesAsync(string searchPattern, string startPath) => Task.FromResult(new List<Application.DTOs.RemoteFileDto>());
        public Task<Application.DTOs.FileDetailsDto> GetFileDetailsAsync(string remotePath) => Task.FromResult(new Application.DTOs.FileDetailsDto());
        public Task ChangePermissionsAsync(string remotePath, string octalMode, bool recursive = false, string? owner = null, string? group = null, string? sudoPassword = null) => Task.CompletedTask;
        public Task<string> PreviewPermissionChangeAsync(string remotePath, bool recursive = true) => Task.FromResult(string.Empty);
        public void Dispose() { }
    }

    [Fact]
    public async Task ConnectAsync_WithCredential_ResolvesUsernameAndPasswordAndCreatesHost()
    {
        // Arrange
        var vault = new FakeVault();
        var credRepo = new FakeCredentialRepository();
        var hostFactory = new FakeSessionHostFactory();
        var auditLogger = new FakeSecureAuditLogger();
        var settingsRepo = new FakeSettingsRepository();
        Func<ISftpService> sftpFactory = () => new FakeSftpService();

        var sessionManager = new SessionManager(vault, credRepo, hostFactory, auditLogger, settingsRepo, sftpFactory, NullLogger<SessionManager>.Instance);
        var session = new Session("Test Session", "localhost", 22, ProtocolType.SSH, credentialId: Guid.NewGuid());

        // Act
        var (host, sftpService, sftpTask) = await sessionManager.ConnectAsync(session);

        // Assert
        Assert.NotNull(host);
        Assert.True(host.IsNativeTerminal);
        Assert.NotNull(sftpService);
        Assert.NotNull(sftpTask);
    }
}
