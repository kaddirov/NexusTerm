// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: SessionHostFactory.cs
// Layer: Infrastructure
// Responsibility: Concrete factory for session hosts.
// =====================================================================

using System.Security;
using Microsoft.Extensions.Logging;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Infrastructure.Services;

namespace NexusTerm.Infrastructure.Factories;

/// <summary>Infrastructure factory for session hosts.</summary>
public sealed class SessionHostFactory : ISessionHostFactory
{
    private readonly IHostKeyVerifier _hostKeyVerifier;
    private readonly ISettingsRepository _settingsRepository;
    private readonly ICrashLogger _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly Func<NexusTerm.Domain.Models.Session, string, SecureString, TimeSpan, NexusTerm.Domain.Models.AppSettings, ISessionHost>? _rdpHostFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionHostFactory"/> class.
    /// </summary>
    /// <param name="hostKeyVerifier">The host key verifier.</param>
    /// <param name="settingsRepository">The settings repository.</param>
    /// <param name="logger">The crash logger.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <param name="rdpHostFactory">Optional factory delegate for creating and starting RDP session hosts.</param>
    public SessionHostFactory(
        IHostKeyVerifier hostKeyVerifier,
        ISettingsRepository settingsRepository,
        ICrashLogger logger,
        ILoggerFactory loggerFactory,
        Func<NexusTerm.Domain.Models.Session, string, SecureString, TimeSpan, NexusTerm.Domain.Models.AppSettings, ISessionHost>? rdpHostFactory = null)
    {
        _hostKeyVerifier = hostKeyVerifier;
        _settingsRepository = settingsRepository;
        _logger = logger;
        _loggerFactory = loggerFactory;
        _rdpHostFactory = rdpHostFactory;
    }
    /// <inheritdoc/>
    public async Task<ISessionHost> CreateHostAsync(NexusTerm.Domain.Models.Session session, string username, SecureString password, string? privateKeyPath = null, System.Threading.CancellationToken cancellationToken = default)
    {
        return session.Protocol switch
        {
            ProtocolType.SSH => await CreateSshHostAsync(session, username, password, privateKeyPath, cancellationToken),
            ProtocolType.RDP => CreateRdpHost(session, username, password),
            ProtocolType.Shell => CreateLocalShellHost(),
            ProtocolType.Serial => CreateSerialHost(session),
            _ => throw new NotSupportedException($"Protocol {session.Protocol} is not supported.")
        };
    }

    private ISessionHost CreateSerialHost(NexusTerm.Domain.Models.Session session)
    {
        int baudRate = session.Port > 0 ? session.Port : 115200;
        int dataBits = 8;
        if (session.Options.TryGetValue("DataBits", out var dbStr) && int.TryParse(dbStr, out var dbVal))
        {
            dataBits = dbVal;
        }

        System.IO.Ports.Parity parity = System.IO.Ports.Parity.None;
        if (session.Options.TryGetValue("Parity", out var parStr) && Enum.TryParse<System.IO.Ports.Parity>(parStr, true, out var parVal))
        {
            parity = parVal;
        }

        System.IO.Ports.StopBits stopBits = System.IO.Ports.StopBits.One;
        if (session.Options.TryGetValue("StopBits", out var sbStr) && Enum.TryParse<System.IO.Ports.StopBits>(sbStr, true, out var sbVal))
        {
            stopBits = sbVal;
        }

        System.IO.Ports.Handshake handshake = System.IO.Ports.Handshake.None;
        if (session.Options.TryGetValue("FlowControl", out var fcStr) && Enum.TryParse<System.IO.Ports.Handshake>(fcStr, true, out var fcVal))
        {
            handshake = fcVal;
        }

        var host = new SerialSessionHost(session.Host, baudRate, dataBits, parity, stopBits, handshake, _loggerFactory.CreateLogger<SerialSessionHost>());
        host.Start();
        return host;
    }

    private ISessionHost CreateLocalShellHost()
    {
        var host = new LocalShellHost();
        host.Start();
        return host;
    }

    private ISessionHost CreateRdpHost(NexusTerm.Domain.Models.Session session, string username, SecureString password)
    {
        if (_rdpHostFactory == null)
        {
            throw new InvalidOperationException("RDP host factory is not registered.");
        }

        var appSettings = _settingsRepository.LoadSettings();
        var timeout = TimeSpan.FromSeconds(appSettings.ConnectionTimeout);
        return _rdpHostFactory(session, username, password, timeout, appSettings);
    }

    private async Task<ISessionHost> CreateSshHostAsync(NexusTerm.Domain.Models.Session session, string username, SecureString password, string? privateKeyPath = null, System.Threading.CancellationToken cancellationToken = default)
    {
        var appSettings = _settingsRepository.LoadSettings();
        var ssh = new SshNativeHost(_hostKeyVerifier, _logger, appSettings);
        var timeout = TimeSpan.FromSeconds(appSettings.ConnectionTimeout);
        await ssh.ConnectAsync(session.Host, session.Port, username, password, privateKeyPath, timeout, cancellationToken, session.UseLegacyMode);
        return ssh;
    }
}
