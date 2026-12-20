// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: GetCredentialForProtocolUseCase.cs
// Layer: Application
// Responsibility: Retrieves credentials filtered by protocol type
// Immutability: Stateless (service class)
// Thread Safety: Thread-Safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using NexusTerm.Application.DTOs;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;

namespace NexusTerm.Application.UseCases;

/// <summary>
/// Use case for retrieving credentials that support a specific protocol.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Application
/// </para>
/// <para>
/// <strong>Workflow:</strong>
/// </para>
/// <list type="number">
///   <item>Query repository for credentials by protocol</item>
///   <item>Map domain entities to presentation DTOs (excludes encrypted passwords)</item>
///   <item>Return read-only collection for UI binding</item>
/// </list>
/// </remarks>
public sealed class GetCredentialForProtocolUseCase
{
    private readonly ICredentialRepository _credentialRepository;
    
    /// <summary>
    /// Initializes a new instance of the <see cref="GetCredentialForProtocolUseCase"/> class.
    /// </summary>
    /// <param name="credentialRepository">The credential repository.</param>
    public GetCredentialForProtocolUseCase(ICredentialRepository credentialRepository)
    {
        _credentialRepository = credentialRepository ?? throw new ArgumentNullException(nameof(credentialRepository));
    }
    
    /// <summary>
    /// Executes the use case to retrieve credentials for a specific protocol.
    /// </summary>
    /// <param name="protocol">The protocol to filter by.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains
    /// a read-only list of credential summaries supporting the specified protocol.
    /// </returns>
    /// <example>
    /// <code>
    /// var useCase = new GetCredentialForProtocolUseCase(repository);
    /// var sshCredentials = await useCase.ExecuteAsync(ProtocolType.SSH);
    /// 
    /// foreach (var cred in sshCredentials)
    /// {
    ///     Console.WriteLine($"{cred.Name}: {cred.Username}");
    /// }
    /// </code>
    /// </example>
    public async Task<IReadOnlyList<CredentialSummaryDto>> ExecuteAsync(ProtocolType protocol)
    {
        // Step 1: Query repository
        var credentials = await _credentialRepository.GetByProtocolAsync(protocol);
        
        // Step 2: Map to DTOs (excludes encrypted passwords for security).
        // IconKey and PrivateKeyPath MUST be mapped here — otherwise the edit
        // dialog pre-fills defaults and every save overwrites the stored
        // custom icon and private key path (regression guard).
        var dtos = credentials.Select(c => new CredentialSummaryDto
        {
            Id = c.Id,
            Name = c.Name,
            Username = c.Username,
            SupportedProtocols = c.SupportedProtocols,
            CreatedAt = c.CreatedAt,
            LastUsedAt = c.LastUsedAt,
            IconKey = c.IconKey,
            PrivateKeyPath = c.PrivateKeyPath
        }).ToList();
        
        // Step 3: Return read-only collection
        return dtos.AsReadOnly();
    }
}
