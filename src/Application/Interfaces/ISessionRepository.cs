// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: ISessionRepository.cs
// Layer: Application
// Responsibility: Interface for session persistence.
// =====================================================================

using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Interface for session persistence.
/// </summary>
public interface ISessionRepository
{
    /// <summary>Gets a session by ID.</summary>
    Task<Session?> GetByIdAsync(Guid id);
    /// <summary>Gets all sessions.</summary>
    Task<IEnumerable<Session>> GetAllAsync(bool decryptOptions = true);
    /// <summary>Saves a session.</summary>
    Task SaveAsync(Session session);
    /// <summary>Deletes a session.</summary>
    Task DeleteAsync(Guid id);
}
