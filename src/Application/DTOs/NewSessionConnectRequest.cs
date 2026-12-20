using NexusTerm.Domain.Enums;
using System;
using System.Collections.Generic;

namespace NexusTerm.Application.DTOs;

/// <summary>
/// Data passed from the New Session dialog for connection creation.
/// </summary>
public sealed class NewSessionConnectRequest
{
    /// <summary>
    /// Gets or init the name of the session.
    /// </summary>
    public string SessionName { get; init; } = string.Empty;

    /// <summary>
    /// Gets or init the host address.
    /// </summary>
    public string Host { get; init; } = string.Empty;

    /// <summary>
    /// Gets or init the port number.
    /// </summary>
    public int Port { get; init; }

    /// <summary>
    /// Gets or init the connection protocol type.
    /// </summary>
    public ProtocolType Protocol { get; init; }

    /// <summary>
    /// Gets or init the associated credential identifier.
    /// </summary>
    public Guid? CredentialId { get; init; }

    /// <summary>
    /// Gets or init the name of the associated credential.
    /// </summary>
    public string? CredentialName { get; init; }

    /// <summary>
    /// Gets or init the username for connection.
    /// </summary>
    public string Username { get; init; } = string.Empty;

    /// <summary>
    /// Gets or init a value indicating whether legacy mode should be used.
    /// </summary>
    public bool UseLegacyMode { get; init; }

    /// <summary>
    /// Gets or init additional protocol options.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Options { get; init; }

    /// <summary>
    /// Gets or init the session icon key.
    /// </summary>
    public string IconKey { get; init; } = string.Empty;

    /// <summary>
    /// Gets or init the target folder path where the session should be created.
    /// </summary>
    public string FolderPath { get; init; } = string.Empty;
}
