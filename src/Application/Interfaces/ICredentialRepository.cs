// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: ICredentialRepository.cs
// Layer: Application
// Responsibility: Repository contract for credential persistence operations
// Immutability: Stateless (interface)
// Thread Safety: Implementation-dependent
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Defines the contract for credential repository operations.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Application
/// </para>
/// <para>
/// This interface follows the Repository pattern from Domain-Driven Design.
/// It abstracts persistence details from the Application layer, allowing
/// the Infrastructure layer to provide concrete implementations (e.g., file-based,
/// database, cloud storage).
/// </para>
/// <para>
/// <strong>Dependency Inversion:</strong> The Application layer defines this interface,
/// but the Infrastructure layer implements it. This inverts the dependency direction,
/// keeping the Application layer independent of infrastructure concerns.
/// </para>
/// </remarks>
public interface ICredentialRepository
{
    /// <summary>
    /// Retrieves a credential by its unique identifier.
    /// </summary>
    /// <param name="id">The unique identifier of the credential.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains
    /// the <see cref="Credential"/> if found.
    /// </returns>
    /// <exception cref="CredentialNotFoundException">
    /// Thrown when no credential exists with the specified <paramref name="id"/>.
    /// </exception>
    Task<Credential> GetByIdAsync(Guid id);
    
    /// <summary>
    /// Retrieves all credentials that support the specified protocol.
    /// </summary>
    /// <param name="protocol">The protocol to filter by.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains
    /// a read-only collection of credentials supporting the protocol.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This method uses the <see cref="Credential.SupportsProtocol"/> logic to filter
    /// credentials. A credential supports a protocol if its <see cref="Credential.SupportedProtocols"/>
    /// flags include the specified protocol.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var sshCredentials = await repository.GetByProtocolAsync(ProtocolType.SSH);
    /// foreach (var cred in sshCredentials)
    /// {
    ///     Console.WriteLine($"{cred.Name}: {cred.Username}");
    /// }
    /// </code>
    /// </example>
    Task<IReadOnlyList<Credential>> GetByProtocolAsync(ProtocolType protocol);
    
    /// <summary>
    /// Retrieves all credentials in the repository.
    /// </summary>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains
    /// a read-only collection of all stored credentials.
    /// </returns>
    /// <remarks>
    /// ⚠️ <strong>Security:</strong> This method decrypts ALL credentials. Use with caution
    /// in scenarios with large credential stores. Consider pagination for production use.
    /// </remarks>
    Task<IReadOnlyList<Credential>> GetAllAsync();
    
    /// <summary>
    /// Saves a credential to the repository.
    /// </summary>
    /// <param name="credential">The credential to save.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains
    /// the unique identifier of the saved credential.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <strong>Upsert Behavior:</strong> If a credential with the same <see cref="Credential.Id"/>
    /// exists, it will be updated. Otherwise, a new credential is created.
    /// </para>
    /// <para>
    /// <strong>Security:</strong> The credential's <see cref="Credential.EncryptedPassword"/>
    /// should already be encrypted by the Infrastructure layer's DPAPI vault before
    /// calling this method.
    /// </para>
    /// </remarks>
    Task<Guid> SaveAsync(Credential credential);
    
    /// <summary>
    /// Deletes a credential from the repository.
    /// </summary>
    /// <param name="id">The unique identifier of the credential to delete.</param>
    /// <returns>
    /// A task that represents the asynchronous operation.
    /// </returns>
    /// <exception cref="CredentialNotFoundException">
    /// Thrown when no credential exists with the specified <paramref name="id"/>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <strong>Security:</strong> Implementations should securely wipe the encrypted
    /// credential file/data after deletion to prevent recovery.
    /// </para>
    /// </remarks>
    Task DeleteAsync(Guid id);
    
    /// <summary>
    /// Checks whether a credential with the specified name already exists.
    /// </summary>
    /// <param name="name">The credential name to check.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result is
    /// <see langword="true"/> if a credential with the name exists; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This method is useful for preventing duplicate credential names in the UI.
    /// Name comparison should be case-insensitive.
    /// </para>
    /// </remarks>
    Task<bool> ExistsAsync(string name);
}
