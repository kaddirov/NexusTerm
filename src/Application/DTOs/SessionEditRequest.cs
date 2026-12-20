using NexusTerm.Domain.Enums;
using System;
using System.Collections.Generic;

namespace NexusTerm.Application.DTOs;

/// <summary>
/// Data passed from the Edit Session dialog for session update.
/// </summary>
public sealed class SessionEditRequest
{
    /// <summary>
    /// Gets or init the unique identifier of the session to edit.
    /// </summary>
    public Guid SessionId { get; init; }

    /// <summary>
    /// Gets or init the updated session name.
    /// </summary>
    public string SessionName { get; init; } = string.Empty;

    /// <summary>
    /// Gets or init the updated host address.
    /// </summary>
    public string Host { get; init; } = string.Empty;

    /// <summary>
    /// Gets or init the updated port number.
    /// </summary>
    public int Port { get; init; }

    /// <summary>
    /// Gets or init the updated protocol type.
    /// </summary>
    public ProtocolType Protocol { get; init; }

    /// <summary>
    /// Gets or init the updated credential identifier.
    /// </summary>
    public Guid? CredentialId { get; init; }

    /// <summary>
    /// Gets or init a value indicating whether legacy mode is enabled.
    /// </summary>
    public bool UseLegacyMode { get; init; }

    /// <summary>
    /// Gets or init the updated protocol options.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Options { get; init; }

    /// <summary>
    /// Gets or init the updated icon key.
    /// </summary>
    public string IconKey { get; init; } = string.Empty;
}
