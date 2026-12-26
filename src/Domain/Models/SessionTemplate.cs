// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: SessionTemplate.cs
// Layer: Domain
// Responsibility: Value object / blueprint representing reusable session
//                 defaults (protocol, port, legacy mode, default options, icon).
// =====================================================================

using System;
using System.Collections.Generic;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;

namespace NexusTerm.Domain.Models;

/// <summary>
/// Reusable profile / template for quickly creating pre-configured sessions.
/// Follows the DDD immutable entity/value object pattern.
/// </summary>
public sealed class SessionTemplate
{
    public Guid Id { get; }
    public string Name { get; }
    public string Description { get; }
    public ProtocolType Protocol { get; }
    public int DefaultPort { get; }
    public bool UseLegacyMode { get; }
    public string IconKey { get; }
    public Guid? DefaultCredentialId { get; }
    public IReadOnlyDictionary<string, string> DefaultOptions { get; }

    public SessionTemplate(
        string name,
        ProtocolType protocol,
        int defaultPort,
        Guid? id = null,
        string? description = null,
        bool useLegacyMode = false,
        string iconKey = "internal:connection",
        Guid? defaultCredentialId = null,
        IReadOnlyDictionary<string, string>? defaultOptions = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainValidationException("Template name cannot be empty.");
        }

        if (protocol == ProtocolType.None)
        {
            throw new DomainValidationException("A valid protocol must be specified for the template.");
        }

        if (protocol != ProtocolType.Shell && protocol != ProtocolType.Serial && (defaultPort <= 0 || defaultPort > 65535))
        {
            throw new DomainValidationException("Invalid default port number.");
        }

        if (protocol == ProtocolType.Serial && defaultPort <= 0)
        {
            throw new DomainValidationException("Invalid baud rate.");
        }

        Id = id ?? Guid.NewGuid();
        Name = name.Trim();
        Protocol = protocol;
        DefaultPort = defaultPort;
        Description = description?.Trim() ?? string.Empty;
        UseLegacyMode = useLegacyMode;
        IconKey = string.IsNullOrWhiteSpace(iconKey) ? "internal:connection" : iconKey;
        DefaultCredentialId = defaultCredentialId;
        DefaultOptions = defaultOptions != null 
            ? new Dictionary<string, string>(defaultOptions) 
            : new Dictionary<string, string>();
    }

    /// <summary>
    /// Instantiates a new <see cref="Session"/> configured with this template's default settings.
    /// </summary>
    public Session CreateSession(
        string sessionName,
        string host,
        int? overridePort = null,
        Guid? overrideCredentialId = null,
        string? folderPath = null,
        IReadOnlyDictionary<string, string>? additionalOptions = null)
    {
        var mergedOptions = new Dictionary<string, string>(DefaultOptions);
        if (additionalOptions != null)
        {
            foreach (var kvp in additionalOptions)
            {
                mergedOptions[kvp.Key] = kvp.Value;
            }
        }

        return new Session(
            name: sessionName,
            host: host,
            port: overridePort ?? DefaultPort,
            protocol: Protocol,
            credentialId: overrideCredentialId ?? DefaultCredentialId,
            iconKey: IconKey,
            useLegacyMode: UseLegacyMode,
            options: mergedOptions,
            folderPath: folderPath);
    }

    /// <summary>
    /// Predefined standard templates for rapid setup.
    /// </summary>
    public static SessionTemplate StandardSsh =>
        new("Standard SSH", ProtocolType.SSH, 22, description: "Default SSH configuration with standard security");

    public static SessionTemplate LegacySsh =>
        new("Legacy SSH (Network/Old Linux)", ProtocolType.SSH, 22, description: "SSH profile enabling legacy ciphers & key exchange", useLegacyMode: true);

    public static SessionTemplate StandardRdp =>
        new("Standard RDP", ProtocolType.RDP, 3389, description: "Remote Desktop connection profile");

    public static SessionTemplate SerialCiscoConsole =>
        new("Serial Cisco Console", ProtocolType.Serial, 9600, description: "Standard Cisco serial console (9600 8N1)");
}
