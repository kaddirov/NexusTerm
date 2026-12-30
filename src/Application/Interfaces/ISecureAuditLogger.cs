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

    /// <summary>
    /// Reads recent audit log entries from disk and optionally verifies each entry's HMAC signature.
    /// </summary>
    /// <param name="verifyIntegrity">Whether to compute and validate HMAC signatures for each entry.</param>
    /// <param name="maxEntries">Maximum number of most-recent entries to return.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The parsed audit log records, newest first.</returns>
    Task<IReadOnlyList<AuditLogRecord>> ReadAuditLogAsync(
        bool verifyIntegrity = true,
        int maxEntries = 500,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<AuditLogRecord>>(Array.Empty<AuditLogRecord>());
    }
}

/// <summary>
/// Represents a parsed audit log entry with its HMAC integrity verification status.
/// </summary>
/// <param name="Timestamp">The UTC timestamp of the audit event.</param>
/// <param name="EventType">The event type identifier.</param>
/// <param name="Details">A human-readable summary of the event details.</param>
/// <param name="IsIntegrityValid">
/// <c>true</c> if the HMAC signature is valid, <c>false</c> if tampered, missing, or malformed,
/// or <c>null</c> if integrity verification was not requested.
/// </param>
/// <param name="SourceFile">The log file name containing this entry.</param>
public sealed record AuditLogRecord(
    DateTime Timestamp,
    string EventType,
    string Details,
    bool? IsIntegrityValid,
    string SourceFile);
