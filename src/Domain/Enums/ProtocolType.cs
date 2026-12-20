// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: ProtocolType.cs
// Layer: Domain
// Responsibility: Defines supported connection protocol types
// Immutability: Immutable (enum)
// Thread Safety: Thread-Safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

namespace NexusTerm.Domain.Enums;

/// <summary>
/// Specifies the network protocols supported by NexusTerm for remote connections.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Domain
/// </para>
/// <para>
/// This enumeration uses the <see cref="FlagsAttribute"/> to support multiple
/// protocol assignments per credential. For example, a single credential could
/// support both SSH and SFTP.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Single protocol
/// ProtocolType sshOnly = ProtocolType.SSH;
/// 
/// // Multiple protocols using bitwise OR
/// ProtocolType sshAndSftp = ProtocolType.SSH | ProtocolType.SFTP;
/// 
/// // Check if protocol is supported
/// bool supportsRdp = (sshAndSftp &amp; ProtocolType.RDP) == ProtocolType.RDP; // false
/// </code>
/// </example>
[Flags]
public enum ProtocolType
{
    /// <summary>
    /// No protocol specified.
    /// </summary>
    None = 0,
    
    /// <summary>
    /// Secure Shell (SSH) protocol for remote terminal access.
    /// </summary>
    /// <remarks>
    /// Default port: 22. Implemented via SSH.NET native client.
    /// </remarks>
    SSH = 1,
    
    /// <summary>
    /// Remote Desktop Protocol (RDP) for Windows remote desktop access.
    /// </summary>
    /// <remarks>
    /// Default port: 3389. Implemented via AxMsRdpClient9 ActiveX control.
    /// </remarks>
    RDP = 2,

    /// <summary>
    /// Local shell (CMD or PowerShell) protocol.
    /// </summary>
    Shell = 4,

    /// <summary>
    /// SSH File Transfer Protocol (SFTP) for secure file browsing and transfer.
    /// </summary>
    /// <remarks>
    /// Default port: 22. Implemented via SSH.NET SFTP client.
    /// </remarks>
    SFTP = 8,

    /// <summary>
    /// Serial / COM Port communication (RS-232 / UART).
    /// </summary>
    Serial = 16
}
