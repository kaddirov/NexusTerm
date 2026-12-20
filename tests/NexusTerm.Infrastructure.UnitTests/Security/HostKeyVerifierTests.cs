using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Infrastructure.UnitTests.Security;

public sealed class HostKeyVerifierTests
{
    private sealed class InMemorySettingsRepository : ISettingsRepository
    {
        public AppSettings Settings { get; set; } = new();
        public int SaveCount { get; private set; }

        public AppSettings LoadSettings() => Settings;

        public void SaveSettings(AppSettings settings)
        {
            Settings = settings;
            SaveCount++;
        }
    }

    private sealed class StubHostKeyUiService : IHostKeyUiService
    {
        public bool NewKeyResult { get; init; }
        public bool ChangedKeyResult { get; init; }
        public int ConfirmNewKeyCalls { get; private set; }
        public int ConfirmChangedKeyCalls { get; private set; }

        public bool ConfirmNewKey(string host, int port, string algorithm, string fingerprint)
        {
            ConfirmNewKeyCalls++;
            return NewKeyResult;
        }

        public bool ConfirmChangedKey(string host, int port, string algorithm, string oldFingerprint, string newFingerprint)
        {
            ConfirmChangedKeyCalls++;
            return ChangedKeyResult;
        }

        public Task<bool> ConfirmNewKeyAsync(string host, int port, string algorithm, string fingerprint)
            => Task.FromResult(ConfirmNewKey(host, port, algorithm, fingerprint));

        public Task<bool> ConfirmChangedKeyAsync(string host, int port, string algorithm, string oldFingerprint, string newFingerprint)
            => Task.FromResult(ConfirmChangedKey(host, port, algorithm, oldFingerprint, newFingerprint));
    }

    [Fact]
    public void Verify_KnownHostWithMatchingFingerprint_ReturnsTrueWithoutPrompt()
    {
        var repo = new InMemorySettingsRepository();
        repo.Settings.Ssh.KnownHosts["10.0.0.1:22"] = "SHA256:abc";
        var ui = new StubHostKeyUiService();
        var sut = new HostKeyVerifier(repo, ui);

        bool result = sut.Verify("10.0.0.1", 22, "ssh-ed25519", "SHA256:abc", []);

        Assert.True(result);
        Assert.Equal(0, ui.ConfirmNewKeyCalls);
        Assert.Equal(0, ui.ConfirmChangedKeyCalls);
        Assert.Equal(0, repo.SaveCount);
    }

    [Fact]
    public void Verify_NewHostAccepted_SavesFingerprintAndReturnsTrue()
    {
        var repo = new InMemorySettingsRepository();
        var ui = new StubHostKeyUiService { NewKeyResult = true };
        var sut = new HostKeyVerifier(repo, ui);

        bool result = sut.Verify("10.0.0.2", 22, "ssh-ed25519", "SHA256:new", []);

        Assert.True(result);
        Assert.Equal(1, ui.ConfirmNewKeyCalls);
        Assert.Equal(1, repo.SaveCount);
        Assert.Equal("SHA256:new", repo.Settings.Ssh.KnownHosts["10.0.0.2:22"]);
    }

    [Fact]
    public void Verify_NewHostRejected_DoesNotSaveAndReturnsFalse()
    {
        var repo = new InMemorySettingsRepository();
        var ui = new StubHostKeyUiService { NewKeyResult = false };
        var sut = new HostKeyVerifier(repo, ui);

        bool result = sut.Verify("10.0.0.3", 22, "ssh-ed25519", "SHA256:new", []);

        Assert.False(result);
        Assert.Equal(1, ui.ConfirmNewKeyCalls);
        Assert.Equal(0, repo.SaveCount);
        Assert.False(repo.Settings.Ssh.KnownHosts.ContainsKey("10.0.0.3:22"));
    }

    [Fact]
    public void Verify_ChangedKeyRejected_KeepsOldFingerprintAndReturnsFalse()
    {
        var repo = new InMemorySettingsRepository();
        repo.Settings.Ssh.KnownHosts["10.0.0.4:22"] = "SHA256:old";
        var ui = new StubHostKeyUiService { ChangedKeyResult = false };
        var sut = new HostKeyVerifier(repo, ui);

        bool result = sut.Verify("10.0.0.4", 22, "ssh-ed25519", "SHA256:mitm", []);

        Assert.False(result);
        Assert.Equal(1, ui.ConfirmChangedKeyCalls);
        Assert.Equal(0, repo.SaveCount);
        Assert.Equal("SHA256:old", repo.Settings.Ssh.KnownHosts["10.0.0.4:22"]);
    }

    [Fact]
    public void Verify_ChangedKeyAccepted_UpdatesFingerprintAndReturnsTrue()
    {
        var repo = new InMemorySettingsRepository();
        repo.Settings.Ssh.KnownHosts["10.0.0.5:22"] = "SHA256:old";
        var ui = new StubHostKeyUiService { ChangedKeyResult = true };
        var sut = new HostKeyVerifier(repo, ui);

        bool result = sut.Verify("10.0.0.5", 22, "ssh-ed25519", "SHA256:rotated", []);

        Assert.True(result);
        Assert.Equal(1, ui.ConfirmChangedKeyCalls);
        Assert.Equal(1, repo.SaveCount);
        Assert.Equal("SHA256:rotated", repo.Settings.Ssh.KnownHosts["10.0.0.5:22"]);
    }
}
