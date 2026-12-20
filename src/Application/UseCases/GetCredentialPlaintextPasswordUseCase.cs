// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: GetCredentialPlaintextPasswordUseCase.cs
// Layer: Application
// Responsibility: Retrieves and decrypts a credential's password securely
// Immutability: Stateless (service class)
// Thread Safety: Thread-Safe
// =====================================================================

using System.Security;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Application.UseCases;

/// <summary>
/// Use case for retrieving the plaintext password of a credential.
/// </summary>
public sealed class GetCredentialPlaintextPasswordUseCase
{
    private readonly ICredentialRepository _credentialRepository;
    private readonly IDpapiVault _dpapiVault;
    private readonly ISecureAuditLogger _auditLogger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetCredentialPlaintextPasswordUseCase"/> class.
    /// </summary>
    /// <param name="credentialRepository">The credential repository.</param>
    /// <param name="dpapiVault">The DPAPI vault for decryption.</param>
    /// <param name="auditLogger">The secure audit logger.</param>
    public GetCredentialPlaintextPasswordUseCase(
        ICredentialRepository credentialRepository,
        IDpapiVault dpapiVault,
        ISecureAuditLogger auditLogger)
    {
        _credentialRepository = credentialRepository ?? throw new ArgumentNullException(nameof(credentialRepository));
        _dpapiVault = dpapiVault ?? throw new ArgumentNullException(nameof(dpapiVault));
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
    }

    /// <summary>
    /// Executes the use case to retrieve and decrypt a credential's password.
    /// Caller is responsible for disposing the returned SecureString.
    /// </summary>
    public async Task<SecureString> ExecuteAsync(Guid credentialId)
    {
        var credential = await _credentialRepository.GetByIdAsync(credentialId);
        
        await _auditLogger.LogCredentialAccessAsync(credentialId, credential.Name, "Read Password for Edit");
        await _auditLogger.LogDecryptionAsync(credentialId);
        
        return await _dpapiVault.DecryptAsync(credential.EncryptedPassword);
    }
}
