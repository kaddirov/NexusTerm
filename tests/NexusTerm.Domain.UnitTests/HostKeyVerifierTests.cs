using System;
using System.Collections.Generic;
using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class HostKeyVerifierTests
{
    private sealed class FakeUiService : IHostKeyUiService
    {
        public bool NewKeyAnswer { get; set; } = true;
        public bool ChangedKeyAnswer { get; set; }
        public int PromptCount { get; private set; }

        public bool ConfirmNewKey(string host, int port, string algorithm, string fingerprint)
        {
            PromptCount++;
            return NewKeyAnswer;
        }

        public bool ConfirmChangedKey(string host, int port, string algorithm, string oldFingerprint, string newFingerprint)
        {
            PromptCount++;
            return ChangedKeyAnswer;
        }

        public Task<bool> ConfirmNewKeyAsync(string host, int port, string algorithm, string fingerprint)
            => Task.FromResult(ConfirmNewKey(host, port, algorithm, fingerprint));

        public Task<bool> ConfirmChangedKeyAsync(string host, int port, string algorithm, string oldFingerprint, string newFingerprint)
            => Task.FromResult(ConfirmChangedKey(host, port, algorithm, oldFingerprint, newFingerprint));
    }

    private sealed class FakeSettingsRepository : ISettingsRepository
    {
        public AppSettings Settings { get; private set; } = new AppSettings();
        public int SaveCount { get; private set; }
        public AppSettings LoadSettings() => Settings;
        public void SaveSettings(AppSettings settings)
        {
            Settings = settings;
            SaveCount++;
        }
    }

    private static (HostKeyVerifier Verifier, FakeUiService Ui, FakeSettingsRepository Repo) Create(
        bool newKeyAnswer = true, bool changedKeyAnswer = false)
    {
        var ui = new FakeUiService { NewKeyAnswer = newKeyAnswer, ChangedKeyAnswer = changedKeyAnswer };
        var repo = new FakeSettingsRepository();
        return (new HostKeyVerifier(repo, ui), ui, repo);
    }

    [Fact]
    public void Verify_KnownHostMatchingFingerprint_ReturnsTrueWithoutPrompt()
    {
        var (verifier, ui, repo) = Create();
        repo.Settings.Ssh.KnownHosts["host1:22"] = "AA:BB";

        bool result = verifier.Verify("host1", 22, "ssh-ed25519", "AA:BB", new byte[] { 1 });

        Assert.True(result);
        Assert.Equal(0, ui.PromptCount); // no dialog on trusted match
        Assert.Equal(0, repo.SaveCount);
    }

    [Fact]
    public void Verify_NewHostTrusted_PersistsFingerprintWithoutPromptOnNextConnect()
    {
        var (verifier, ui, repo) = Create(newKeyAnswer: true);

        bool first = verifier.Verify("host2", 2222, "ssh-rsa", "CC:DD", new byte[] { 2 });

        Assert.True(first);
        Assert.Equal(1, ui.PromptCount);
        Assert.Equal("CC:DD", repo.Settings.Ssh.KnownHosts["host2:2222"]);

        // Second connection must be silent
        bool second = verifier.Verify("host2", 2222, "ssh-rsa", "CC:DD", new byte[] { 2 });
        Assert.True(second);
        Assert.Equal(1, ui.PromptCount);
    }

    [Fact]
    public void Verify_NewHostRefused_ReturnsFalseAndDoesNotPersist()
    {
        var (verifier, ui, repo) = Create(newKeyAnswer: false);

        bool result = verifier.Verify("host3", 22, "ssh-ed25519", "EE:FF", new byte[] { 3 });

        Assert.False(result);
        Assert.Empty(repo.Settings.Ssh.KnownHosts);
    }

    [Fact]
    public void Verify_ChangedKeyAccepted_UpdatesStoredFingerprint()
    {
        var (verifier, _, repo) = Create(changedKeyAnswer: true);
        repo.Settings.Ssh.KnownHosts["host4:22"] = "OLD";

        bool result = verifier.Verify("host4", 22, "ssh-ed25519", "NEW", new byte[] { 4 });

        Assert.True(result);
        Assert.Equal("NEW", repo.Settings.Ssh.KnownHosts["host4:22"]);
    }

    [Fact]
    public void Verify_ChangedKeyRefused_ReturnsFalseAndKeepsOldFingerprint()
    {
        var (verifier, _, repo) = Create(changedKeyAnswer: false);
        repo.Settings.Ssh.KnownHosts["host5:22"] = "OLD";

        bool result = verifier.Verify("host5", 22, "ssh-ed25519", "NEW", new byte[] { 5 });

        Assert.False(result);
        Assert.Equal("OLD", repo.Settings.Ssh.KnownHosts["host5:22"]);
    }
}
