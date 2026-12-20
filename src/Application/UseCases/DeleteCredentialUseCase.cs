// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: DeleteCredentialUseCase.cs
// Layer: Application
// Responsibility: Orchestrates credential deletion with audit logging
// Immutability: Stateless (service class)
// Thread Safety: Thread-Safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Exceptions;

namespace NexusTerm.Application.UseCases;

/// <summary>
/// Use case for securely deleting a credential.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Application
/// </para>
/// <para>
/// <strong>Workflow:</strong>
/// </para>
/// <list type="number">
///   <item>Retrieve credential to get name (for audit log)</item>
///   <item>Delete credential via repository</item>
///   <item>Log audit event</item>
/// </list>
/// </remarks>
public sealed class DeleteCredentialUseCase
{
    private readonly ICredentialRepository _credentialRepository;
    private readonly ISecureAuditLogger _auditLogger;
    
    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteCredentialUseCase"/> class.
    /// </summary>
    /// <param name="credentialRepository">The credential repository.</param>
    /// <param name="auditLogger">The security audit logger.</param>
    public DeleteCredentialUseCase(
        ICredentialRepository credentialRepository,
        ISecureAuditLogger auditLogger)
    {
        _credentialRepository = credentialRepository ?? throw new ArgumentNullException(nameof(credentialRepository));
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
    }
    
    /// <summary>
    /// Executes the delete credential use case.
    /// </summary>
    /// <param name="credentialId">The unique identifier of the credential to delete.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    /// <exception cref="CredentialNotFoundException">
    /// Thrown when no credential exists with the specified <paramref name="credentialId"/>.
    /// </exception>
    public async Task ExecuteAsync(Guid credentialId)
    {
        // Step 1: Retrieve credential for audit logging (throws if not found)
        var credential = await _credentialRepository.GetByIdAsync(credentialId);
        
        // Step 2: Delete via repository (securely wipes encrypted file)
        await _credentialRepository.DeleteAsync(credentialId);
        
        // Step 3: Log audit event
        await _auditLogger.LogCredentialAccessAsync(credentialId, credential.Name, "Delete");
    }
}
