// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: ISessionHostFactory.cs
// Layer: Application
// Responsibility: Factory for creating session hosts.
// =====================================================================

using NexusTerm.Domain.Enums;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Factory for creating session hosts based on protocol type.
/// </summary>
public interface ISessionHostFactory
{
    /// <summary>
    /// Creates a session host based on the session configuration.
    /// </summary>
    Task<ISessionHost> CreateHostAsync(NexusTerm.Domain.Models.Session session, string username, System.Security.SecureString password, string? privateKeyPath = null, System.Threading.CancellationToken cancellationToken = default);
}
