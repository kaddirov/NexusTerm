using System.Security;
using Microsoft.Extensions.Logging;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Services;

/// <summary>
/// Manages active connections and their associated tab ViewModels.
/// </summary>
public sealed class SessionManager
{
    private readonly IDpapiVault _vault;
    private readonly ICredentialRepository _credentialRepository;
    private readonly ISessionHostFactory _hostFactory;
    private readonly ISecureAuditLogger _auditLogger;
    private readonly ISettingsRepository _settingsRepository;
    private readonly Func<ISftpService> _sftpServiceFactory;
    private readonly ILogger<SessionManager> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionManager"/> class.
    /// </summary>
    public SessionManager(
        IDpapiVault vault,
        ICredentialRepository credentialRepository,
        ISessionHostFactory hostFactory,
        ISecureAuditLogger auditLogger,
        ISettingsRepository settingsRepository,
        Func<ISftpService> sftpServiceFactory,
        ILogger<SessionManager> logger)
    {
        _vault = vault ?? throw new ArgumentNullException(nameof(vault));
        _credentialRepository = credentialRepository ?? throw new ArgumentNullException(nameof(credentialRepository));
        _hostFactory = hostFactory ?? throw new ArgumentNullException(nameof(hostFactory));
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
        _settingsRepository = settingsRepository ?? throw new ArgumentNullException(nameof(settingsRepository));
        _sftpServiceFactory = sftpServiceFactory ?? throw new ArgumentNullException(nameof(sftpServiceFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Connects to a remote session and optionally an SFTP service concurrently.</summary>
    /// <param name="session">The session to connect to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="overrideUsername">Optional username to use when no credential is attached to the session.</param>
    public async Task<(ISessionHost Host, ISftpService? SftpService, Task? SftpConnectTask)> ConnectAsync(Session session, System.Threading.CancellationToken cancellationToken = default, string? overrideUsername = null)
    {
        _logger.LogInformation("Connecting to session '{SessionName}' using protocol {Protocol} to {Host}:{Port}", session.Name, session.Protocol, session.Host, session.Port);
        // 1. Resolve credentials
        string username = !string.IsNullOrEmpty(overrideUsername) ? overrideUsername : "root";
        SecureString securePassword = new SecureString();
        string? privateKeyPath = null;

        if (session.CredentialId.HasValue)
        {
            var cred = await _credentialRepository.GetByIdAsync(session.CredentialId.Value);
            username = cred.Username;

            securePassword = await _vault.DecryptAsync(cred.EncryptedPassword);

            privateKeyPath = cred.PrivateKeyPath;

            // Non-blocking credential access audit logging
            _ = _auditLogger.LogCredentialAccessAsync(cred.Id, cred.Name, $"Used for session: {session.Name}");
        }

        cancellationToken.ThrowIfCancellationRequested();

        ISftpService? sftpService = null;
        Task? sftpConnectTask = null;

        // 2. Create and start host via factory
        try
        {
            var host = await _hostFactory.CreateHostAsync(session, username, securePassword, privateKeyPath, cancellationToken);
            _logger.LogInformation("Successfully connected to session '{SessionName}'", session.Name);

            // Audit log connection success and update credential LastUsedAt in background without blocking UI
            if (session.CredentialId.HasValue)
            {
                Guid credId = session.CredentialId.Value;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _auditLogger.LogConnectionAttemptAsync(credId, session.Protocol.ToString(), session.Host, true);
                        var cred = await _credentialRepository.GetByIdAsync(credId);
                        var usedCred = cred.MarkAsUsed();
                        await _credentialRepository.SaveAsync(usedCred);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to update LastUsedAt timestamp for credential {CredentialId}", credId);
                    }
                });
            }

            // 3. Setup SFTP if applicable (started after SSH host is connected to guarantee host key verification is complete)
            if (session.Protocol == ProtocolType.SSH)
            {
                sftpService = _sftpServiceFactory();
                var timeout = TimeSpan.FromSeconds(_settingsRepository.LoadSettings().ConnectionTimeout);
                // Start connection in background with a slight delay so we don't block the SSH terminal session setup or collide with it
                sftpConnectTask = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(1000, cancellationToken);
                        await sftpService.ConnectAsync(session.Host, session.Port, username, securePassword, privateKeyPath, timeout, cancellationToken);
                    }
                    finally
                    {
                        securePassword.Dispose();
                    }
                });
            }
            else
            {
                securePassword.Dispose();
            }

            return (host, sftpService, sftpConnectTask);
        }
        catch (Exception ex)
        {
            securePassword.Dispose();
            _logger.LogError(ex, "Failed to connect to session '{SessionName}'", session.Name);
            if (session.CredentialId.HasValue)
            {
                await _auditLogger.LogConnectionAttemptAsync(session.CredentialId.Value, session.Protocol.ToString(), session.Host, false);
            }
            sftpService?.Dispose();
            throw; // Rethrow original exception
        }
    }

    /// <summary>Connects using a URI string (e.g. ssh://user@host:22).</summary>
    /// <param name="connectionUri">The connection URI.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<(ISessionHost Host, ISftpService? SftpService, Task? SftpConnectTask)> ConnectUriAsync(string connectionUri, System.Threading.CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(connectionUri))
        {
            throw new ArgumentException("Connection URI cannot be empty.");
        }

        // Fallback if schema is missing (e.g., admin@192.168.1.50)
        if (!connectionUri.Contains("://"))
        {
            connectionUri = "ssh://" + connectionUri;
        }

        if (!Uri.TryCreate(connectionUri, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("Invalid connection URI format.");
        }

        string host = uri.Host;
        int port = uri.Port;
        if (port <= 0)
        {
            port = string.Equals(uri.Scheme, "rdp", StringComparison.OrdinalIgnoreCase) ? 3389 : 22;
        }

        ProtocolType protocol = uri.Scheme.ToUpperInvariant() switch
        {
            "SSH" => ProtocolType.SSH,
            "RDP" => ProtocolType.RDP,
            _ => ProtocolType.SSH
        };
        string username = uri.UserInfo;

        Guid? credentialId = null;
        if (!string.IsNullOrEmpty(username))
        {
            var creds = await _credentialRepository.GetAllAsync();
            var bestMatch = creds.FirstOrDefault(c => string.Equals(c.Username, username, StringComparison.OrdinalIgnoreCase) && c.SupportsProtocol(protocol));
            credentialId = bestMatch?.Id;
        }

        string sessionName = $"Quick Connect: {host}";
        var session = new Session(sessionName, host, port, protocol, credentialId: credentialId);

        return await ConnectAsync(session, cancellationToken, string.IsNullOrEmpty(username) ? null : username);
    }

}
