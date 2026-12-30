// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: CredentialSummaryDto.cs
// Layer: Application
// Responsibility: Data Transfer Object for credential presentation
// Immutability: Immutable (init-only properties)
// Thread Safety: Thread-Safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using NexusTerm.Domain.Enums;

namespace NexusTerm.Application.DTOs;

/// <summary>
/// Represents a presentation-safe summary of a credential (excludes sensitive data).
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Application
/// </para>
/// <para>
/// <strong>Security:</strong> This DTO intentionally EXCLUDES the encrypted password.
/// It is safe to display in UI or serialize to logs.
/// </para>
/// <para>
/// <strong>Immutability:</strong> Uses init-only properties for immutability.
/// </para>
/// </remarks>
public sealed record CredentialSummaryDto
{
    /// <summary>
    /// Gets the unique identifier of the credential.
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>
    /// Gets the human-readable name of the credential.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Gets the username associated with the credential.
    /// </summary>
    public string Username { get; init; } = string.Empty;

    /// <summary>
    /// Gets the protocols supported by this credential.
    /// </summary>
    public ProtocolType SupportedProtocols { get; init; }

    /// <summary>
    /// Gets the timestamp when the credential was created.
    /// </summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>
    /// Gets the timestamp when the credential was last used, or null if never used.
    /// </summary>
    public DateTime? LastUsedAt { get; init; }

    /// <summary>
    /// Gets the identifier/key for the icon associated with this credential.
    /// </summary>
    public string IconKey { get; init; } = "internal:connection";

    /// <summary>
    /// Gets the path to the SSH private key file.
    /// </summary>
    public string? PrivateKeyPath { get; init; }

    /// <summary>
    /// Gets a comma-separated string of supported protocol names for UI display.
    /// </summary>
    /// <example>
    /// <code>
    /// var dto = new CredentialSummaryDto 
    /// { 
    ///     SupportedProtocols = ProtocolType.SSH | ProtocolType.SFTP 
    /// };
    /// Console.WriteLine(dto.ProtocolsDisplayText); // "SSH, SFTP"
    /// </code>
    /// </example>
    public string ProtocolsDisplayText
    {
        get
        {
            if (SupportedProtocols == ProtocolType.None)
            {
                return "None";
            }

            var protocols = new List<string>();

            if ((SupportedProtocols & ProtocolType.SSH) == ProtocolType.SSH)
            {
                protocols.Add("SSH");
            }
            if ((SupportedProtocols & ProtocolType.RDP) == ProtocolType.RDP)
            {
                protocols.Add("RDP");
            }
            if ((SupportedProtocols & ProtocolType.SFTP) == ProtocolType.SFTP)
            {
                protocols.Add("SFTP");
            }
            if ((SupportedProtocols & ProtocolType.Shell) == ProtocolType.Shell)
            {
                protocols.Add("Shell");
            }
            if ((SupportedProtocols & ProtocolType.Serial) == ProtocolType.Serial)
            {
                protocols.Add("Serial");
            }

            return string.Join(", ", protocols);
        }
    }
}
