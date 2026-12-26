// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: Session.cs
// Layer: Domain
// Responsibility: Aggregate root and entity for a remote connection session.
// Immutability: Controlled Domain Entity where identity is strictly immutable
//               and state modifications are guarded by domain validation methods
//               like UpdateDetails and MarkConnected.
// Architecture Design:
//   Credential uses an immutable copy pattern for memory security of secrets.
//   Session is modeled as a classic DDD Entity with stable lifetime identity.
// =====================================================================

using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace NexusTerm.Domain.Models;

/// <summary>
/// Represents a configured remote connection session (SSH, RDP, etc.).
/// Modeled as a Domain Entity with guarded state mutations and invariant validation.
/// </summary>
public sealed class Session
{
    private static readonly Regex HostnamePattern =
        new(@"^[a-zA-Z0-9.\-_]+$", RegexOptions.Compiled);

    /// <summary>
    /// Validates a host address: hostname/FQDN, IPv4, or IPv6.
    /// IPv6 is accepted bare (<c>2001:db8::1</c>, <c>::1</c>) or bracketed (<c>[::1]</c>).
    /// </summary>
    internal static bool IsValidHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        host = host.Trim();
        if (host.Contains(' '))
        {
            return false;
        }

        if (HostnamePattern.IsMatch(host))
        {
            return true;
        }

        // IPv6 path: only strings containing ':' are candidates, so the loose
        // IPAddress.TryParse fallback can never accept plain integers like "1".
        string candidate = host.StartsWith('[') && host.EndsWith(']')
            ? host[1..^1]
            : host;

        return candidate.Contains(':')
            && System.Net.IPAddress.TryParse(candidate, out var ip)
            && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6;
    }

    public Guid Id { get; }
    public string Name { get; private set; }
    public string Host { get; private set; }
    public int Port { get; private set; }
    public ProtocolType Protocol { get; }
    public Guid? CredentialId { get; private set; }
    public string IconKey { get; private set; }
    public string FolderPath { get; private set; }
    public DateTime CreatedAt { get; }
    public DateTime? LastConnectedAt { get; private set; }

    /// <summary>
    /// Initializes a new Session.
    /// </summary>
    public Session(
        string name,
        string host,
        int port,
        ProtocolType protocol,
        Guid? id = null,
        Guid? credentialId = null,
        string iconKey = "internal:connection",
        bool useLegacyMode = false,
        IReadOnlyDictionary<string, string>? options = null,
        string? folderPath = null,
        DateTime? createdAt = null,
        DateTime? lastConnectedAt = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainValidationException("Session name cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            throw new DomainValidationException("Host address cannot be empty.");
        }

        if (!IsValidHost(host))
        {
            throw new DomainValidationException("Host address contains invalid characters.");
        }

        if (protocol != ProtocolType.Shell && protocol != ProtocolType.Serial && (port <= 0 || port > 65535))
        {
            throw new DomainValidationException("Invalid port number.");
        }

        if (protocol == ProtocolType.Serial && port <= 0)
        {
            throw new DomainValidationException("Invalid baud rate.");
        }

        if (protocol == ProtocolType.None)
        {
            throw new DomainValidationException("A valid protocol must be specified.");
        }

        Id = id ?? Guid.NewGuid();
        Name = name.Trim();
        Host = host.Trim();
        Port = port;
        Protocol = protocol;
        CredentialId = credentialId;
        IconKey = iconKey;
        FolderPath = folderPath ?? string.Empty;
        UseLegacyMode = useLegacyMode;
        Options = options != null ? new Dictionary<string, string>(options) : new Dictionary<string, string>();
        CreatedAt = createdAt ?? DateTime.UtcNow;
        LastConnectedAt = lastConnectedAt;
    }

    public bool UseLegacyMode { get; private set; } // Kept for backward compat, but also synced to Options
    public IReadOnlyDictionary<string, string> Options { get; private set; }

    /// <summary>
    /// Creates a new <see cref="Session"/> instance with updated details (immutable copy pattern).
    /// </summary>
    public Session WithDetails(
        string name, 
        string host, 
        int port, 
        Guid? credentialId, 
        string iconKey, 
        bool useLegacyMode,
        IReadOnlyDictionary<string, string>? options = null,
        string? folderPath = null)
    {
        return new Session(
            name: name,
            host: host,
            port: port,
            protocol: Protocol,
            id: Id,
            credentialId: credentialId,
            iconKey: iconKey,
            useLegacyMode: useLegacyMode,
            options: options ?? Options,
            folderPath: folderPath ?? FolderPath,
            createdAt: CreatedAt,
            lastConnectedAt: LastConnectedAt);
    }

    /// <summary>
    /// Creates a new <see cref="Session"/> instance with an updated folder path.
    /// </summary>
    public Session WithFolderPath(string newFolderPath)
    {
        return new Session(
            name: Name,
            host: Host,
            port: Port,
            protocol: Protocol,
            id: Id,
            credentialId: CredentialId,
            iconKey: IconKey,
            useLegacyMode: UseLegacyMode,
            options: Options,
            folderPath: newFolderPath,
            createdAt: CreatedAt,
            lastConnectedAt: LastConnectedAt);
    }

    /// <summary>
    /// Creates a new <see cref="Session"/> instance with an updated icon key.
    /// </summary>
    public Session WithIconKey(string newIconKey)
    {
        return new Session(
            name: Name,
            host: Host,
            port: Port,
            protocol: Protocol,
            id: Id,
            credentialId: CredentialId,
            iconKey: newIconKey,
            useLegacyMode: UseLegacyMode,
            options: Options,
            folderPath: FolderPath,
            createdAt: CreatedAt,
            lastConnectedAt: LastConnectedAt);
    }

    /// <summary>
    /// Creates a new <see cref="Session"/> instance with an updated connection timestamp.
    /// </summary>
    public Session WithLastConnected(DateTime connectedAt)
    {
        return new Session(
            name: Name,
            host: Host,
            port: Port,
            protocol: Protocol,
            id: Id,
            credentialId: CredentialId,
            iconKey: IconKey,
            useLegacyMode: UseLegacyMode,
            options: Options,
            folderPath: FolderPath,
            createdAt: CreatedAt,
            lastConnectedAt: connectedAt);
    }

    /// <summary>
    /// Updates the session details in-place.
    /// </summary>
#pragma warning disable S1133 // Do not forget to remove this deprecated code someday
    [Obsolete("Prefer using WithDetails(...) for DDD immutable updates where possible.")]
#pragma warning restore S1133
    public void UpdateDetails(
        string name, 
        string host, 
        int port, 
        Guid? credentialId, 
        string iconKey, 
        bool useLegacyMode,
        IReadOnlyDictionary<string, string>? options = null,
        string? folderPath = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainValidationException("Session name cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            throw new DomainValidationException("Host address cannot be empty.");
        }

        if (!IsValidHost(host))
        {
            throw new DomainValidationException("Host address contains invalid characters.");
        }

        if (Protocol != ProtocolType.Shell && Protocol != ProtocolType.Serial && (port <= 0 || port > 65535))
        {
            throw new DomainValidationException("Invalid port number.");
        }

        if (Protocol == ProtocolType.Serial && port <= 0)
        {
            throw new DomainValidationException("Invalid baud rate.");
        }

        Name = name.Trim();
        Host = host.Trim();
        Port = port;
        CredentialId = credentialId;
        IconKey = iconKey;
        UseLegacyMode = useLegacyMode;
        if (folderPath != null)
        {
            FolderPath = folderPath;
        }

        if (options != null)
        {
            Options = new Dictionary<string, string>(options);
        }
    }

    public void MarkConnected()
    {
        LastConnectedAt = DateTime.UtcNow;
    }
}
