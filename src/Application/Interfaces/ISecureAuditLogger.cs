// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: ISecureAuditLogger.cs
// Layer: Application
// Responsibility: Interface for tamper-evident security audit logging
// Immutability: Stateless (interface)
// Thread Safety: Implementation must be thread-safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Defines the contract for secure audit logging with tamper detection.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Application (interface), Infrastructure (implementation)
/// </para>
/// <para>
/// <strong>Security Requirements:</strong>
/// </para>
/// <list type="bullet">
///   <item>All audit events encrypted at rest</item>
///   <item>HMAC signatures prevent tampering</item>
///   <item>Log file ACLs restricted to current user</item>
///   <item>Rotation policy prevents unbounded growth</item>
/// </list>
/// </remarks>
public interface ISecureAuditLogger
{
    /// <summary>
    /// Logs a credential access event.
    /// </summary>
    /// <param name="credentialId">The unique identifier of the accessed credential.</param>
    /// <param name="credentialName">The name of the credential (for readability).</param>
    /// <param name="action">The action performed (e.g., "Create", "Read", "Update", "Delete").</param>
    /// <returns>A task that represents the asynchronous logging operation.</returns>
    /// <remarks>
    /// <para>
    /// Logged information includes: timestamp (UTC), credential ID/name, action, user SID, machine name.
    /// </para>
    /// </remarks>
    Task LogCredentialAccessAsync(Guid credentialId, string credentialName, string action);
    
    /// <summary>
    /// Logs a connection attempt event.
    /// </summary>
    /// <param name="credentialId">The credential used for the connection.</param>
    /// <param name="protocol">The protocol used (e.g., "SSH", "RDP").</param>
    /// <param name="hostname">The target hostname or IP address.</param>
    /// <param name="success">Whether the connection succeeded.</param>
    /// <returns>A task that represents the asynchronous logging operation.</returns>
    Task LogConnectionAttemptAsync(Guid credentialId, string protocol, string hostname, bool success);
    
    /// <summary>
    /// Logs a decryption operation (for monitoring DPAPI usage).
    /// </summary>
    /// <param name="credentialId">The credential whose password was decrypted.</param>
    /// <returns>A task that represents the asynchronous logging operation.</returns>
    Task LogDecryptionAsync(Guid credentialId);
}
