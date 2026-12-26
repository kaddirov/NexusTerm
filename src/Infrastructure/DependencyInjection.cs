using System;
using Microsoft.Extensions.DependencyInjection;
using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Application.UseCases;
using NexusTerm.Infrastructure.Factories;
using NexusTerm.Infrastructure.Logging;
using NexusTerm.Infrastructure.Persistence;
using NexusTerm.Infrastructure.Security;
using NexusTerm.Infrastructure.Services;

namespace NexusTerm.Infrastructure;

/// <summary>
/// Provides extension methods to register infrastructure and application services in the DI container.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers all infrastructure and application core services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        // ─── Infrastructure Services ───
        services.AddSingleton<SaltStorage>();
        services.AddSingleton<DpapiVault>();
        services.AddSingleton<IDpapiVault>(sp => sp.GetRequiredService<DpapiVault>());
        services.AddSingleton<ICredentialRepository, DpapiCredentialRepository>();
        services.AddSingleton<ISessionRepository, DpapiSessionRepository>();
        services.AddSingleton<ISessionHostFactory, SessionHostFactory>();
        services.AddSingleton<ISecureAuditLogger, SecureAuditLogger>();
        services.AddSingleton<ICrashLogger, CrashLogger>();
        services.AddTransient<ISessionOutputLogger, SessionOutputLogger>();
        services.AddSingleton<IIconService, FileSystemIconService>();
        services.AddSingleton<ISettingsRepository, JsonSettingsRepository>();
        services.AddSingleton<IArchiveService, ArchiveService>();
        services.AddSingleton<IAesEncryptionService, AesEncryptionService>();
        services.AddSingleton<IMasterPasswordService>(sp =>
            new MasterPasswordService(sp.GetRequiredService<IAesEncryptionService>()));
        services.AddSingleton<ISshAgentService, WindowsOpenSshAgentService>();
        services.AddSingleton<ISerialPortDiscoveryService, SerialPortDiscoveryService>();

        // ─── Application Services ───
        services.AddTransient<ISftpService, SshNetSftpService>();
        services.AddTransient<Func<ISftpService>>(sp => () => sp.GetRequiredService<ISftpService>());
        services.AddSingleton<SessionManager>();
        services.AddSingleton<IConfigurationBackupService, ConfigurationBackupService>();
        services.AddSingleton<IHostKeyVerifier, HostKeyVerifier>();
        services.AddSingleton<ICommandLibraryService, CommandLibraryService>();

        // ─── Application Use Cases ───
        services.AddTransient<SaveCredentialUseCase>();
        services.AddTransient<GetCredentialForProtocolUseCase>();
        services.AddTransient<GetCredentialPlaintextPasswordUseCase>();
        services.AddTransient<DeleteCredentialUseCase>();

        return services;
    }
}
