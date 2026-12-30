// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: SaveCredentialUseCase.cs
// Layer: Application
// Responsibility: Orchestrates credential creation/update workflow
// Immutability: Stateless (service class)
// Thread Safety: Thread-Safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System.Security;
using System.Security.Cryptography;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;

namespace NexusTerm.Application.UseCases;

/// <summary>
/// Use case for saving a credential with password encryption and audit logging.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Application
/// </para>
/// <para>
/// <strong>Workflow:</strong>
/// </para>
/// <list type="number">
///   <item>Validate input parameters</item>
///   <item>Encrypt plaintext password via DPAPI vault</item>
///   <item>Create Credential domain object (triggers validation)</item>
///   <item>Persist credential via repository</item>
///   <item>Log audit event</item>
/// </list>
/// <para>
/// <strong>Security:</strong> Plaintext password exists in memory for &lt;500ms during encryption.
/// </para>
/// </remarks>
public sealed class SaveCredentialUseCase
{
    private readonly ICredentialRepository _credentialRepository;
    private readonly IDpapiVault _dpapiVault;
    private readonly ISecureAuditLogger _auditLogger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SaveCredentialUseCase"/> class.
    /// </summary>
    /// <param name="credentialRepository">The credential repository.</param>
    /// <param name="dpapiVault">The DPAPI encryption vault.</param>
    /// <param name="auditLogger">The security audit logger.</param>
    public SaveCredentialUseCase(
        ICredentialRepository credentialRepository,
        IDpapiVault dpapiVault,
        ISecureAuditLogger auditLogger)
    {
        _credentialRepository = credentialRepository ?? throw new ArgumentNullException(nameof(credentialRepository));
        _dpapiVault = dpapiVault ?? throw new ArgumentNullException(nameof(dpapiVault));
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
    }

    /// <summary>
    /// Executes the save credential use case.
    /// </summary>
    /// <param name="request">The credential creation request.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains
    /// the unique identifier of the saved credential.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is null.</exception>
    /// <exception cref="InvalidCredentialException">
    /// Thrown when validation fails (e.g., invalid name, username).
    /// </exception>
    /// <exception cref="CryptographicException">
    /// Thrown when password encryption fails.
    /// </exception>
    /// <example>
    /// <code>
    /// var securePwd = new SecureString();
    /// foreach (char c in "password") securePwd.AppendChar(c);
    /// securePwd.MakeReadOnly();
    /// 
    /// var request = new SaveCredentialRequest
    /// {
    ///     Name = "Production Server",
    ///     Username = "admin",
    ///     PlaintextPassword = securePwd,
    ///     SupportedProtocols = ProtocolType.SSH
    /// };
    /// 
    /// Guid credentialId = await useCase.ExecuteAsync(request);
    /// </code>
    /// </example>
    public async Task<Guid> ExecuteAsync(SaveCredentialRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        byte[] encryptedPassword;

        DateTime? createdAt = null;
        DateTime? lastUsedAt = null;

        if (request.PlaintextPassword != null)
        {
            // Step 2: Encrypt new password via DPAPI vault
            encryptedPassword = await _dpapiVault.EncryptAsync(request.PlaintextPassword);
            if (request.Id != null)
            {
                var existingCredential = await _credentialRepository.GetByIdAsync(request.Id.Value);
                createdAt = existingCredential.CreatedAt;
                lastUsedAt = existingCredential.LastUsedAt;
            }
        }
        else if (request.Id != null)
        {
            // Update without changing the password
            var existingCredential = await _credentialRepository.GetByIdAsync(request.Id.Value);
            encryptedPassword = existingCredential.EncryptedPassword;
            createdAt = existingCredential.CreatedAt;
            lastUsedAt = existingCredential.LastUsedAt;
        }
        else
        {
            throw new ArgumentException("PlaintextPassword cannot be null for a new credential.", nameof(request));
        }

        // Step 3: Create domain object (triggers validation)
        var credential = new Credential(
            name: request.Name,
            username: request.Username,
            encryptedPassword: encryptedPassword,
            supportedProtocols: request.SupportedProtocols,
            iconKey: request.IconKey,
            privateKeyPath: request.PrivateKeyPath,
            id: request.Id,
            createdAt: createdAt,
            lastUsedAt: lastUsedAt
        );

        // Step 4: Persist via repository
        Guid credentialId = await _credentialRepository.SaveAsync(credential);

        // Step 5: Log audit event
        string action = request.Id == null ? "Create" : "Update";
        await _auditLogger.LogCredentialAccessAsync(credentialId, request.Name, action);

        return credentialId;
    }
}

/// <summary>
/// Request object for saving a credential.
/// </summary>
public sealed class SaveCredentialRequest
{
    /// <summary>
    /// Gets or sets the credential ID (null for new credentials).
    /// </summary>
    public Guid? Id { get; set; }

    /// <summary>
    /// Gets or sets the human-readable credential name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the username for authentication.
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the plaintext password (will be encrypted before storage).
    /// </summary>
    /// <remarks>
    /// ⚠️ <strong>Security:</strong> Must be disposed by caller after use case completes.
    /// </remarks>
    public SecureString? PlaintextPassword { get; set; }

    /// <summary>
    /// Gets or sets the supported protocols for this credential.
    /// </summary>
    public ProtocolType SupportedProtocols { get; set; }

    /// <summary>
    /// Gets or sets the icon identifier/key.
    /// </summary>
    public string IconKey { get; set; } = "internal:connection";

    /// <summary>
    /// Gets or sets the path to the SSH private key file.
    /// </summary>
    public string? PrivateKeyPath { get; set; }
}
