using System.Threading.Tasks;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Application.Services;

/// <summary>
/// Default implementation of host key verification logic.
/// </summary>
public sealed class HostKeyVerifier : IHostKeyVerifier
{
    private readonly ISettingsRepository _settingsRepo;
    private readonly IHostKeyUiService _uiService;

    /// <summary>
    /// Initializes a new instance of the <see cref="HostKeyVerifier"/> class.
    /// </summary>
    /// <param name="settingsRepo">The settings repository.</param>
    /// <param name="uiService">The UI service for user confirmation.</param>
    public HostKeyVerifier(ISettingsRepository settingsRepo, IHostKeyUiService uiService)
    {
        _settingsRepo = settingsRepo;
        _uiService = uiService;
    }

    /// <inheritdoc/>
    public async Task<bool> VerifyAsync(string host, int port, string algorithm, string fingerprint, byte[] keyData)
        => await Task.FromResult(Verify(host, port, algorithm, fingerprint, keyData));

    /// <inheritdoc/>
    public bool Verify(string host, int port, string algorithm, string fingerprint, byte[] keyData)
    {
        var settings = _settingsRepo.LoadSettings();
        string key = $"{host}:{port}";

        if (settings.Ssh.KnownHosts.TryGetValue(key, out var knownFingerprint))
        {
            if (knownFingerprint == fingerprint)
            {
                return true;
            }

            // Key mismatch!
            bool accepted = _uiService.ConfirmChangedKey(host, port, algorithm, knownFingerprint, fingerprint);
            if (accepted)
            {
                settings.Ssh.KnownHosts[key] = fingerprint;
                _settingsRepo.SaveSettings(settings);
            }
            return accepted;
        }

        // New key
        bool trusted = _uiService.ConfirmNewKey(host, port, algorithm, fingerprint);
        if (trusted)
        {
            settings.Ssh.KnownHosts[key] = fingerprint;
            _settingsRepo.SaveSettings(settings);
        }
        return trusted;
    }
}
