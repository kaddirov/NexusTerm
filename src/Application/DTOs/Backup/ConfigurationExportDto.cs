using NexusTerm.Domain.Enums;
using System.Collections.Generic;

namespace NexusTerm.Application.DTOs.Backup;

/// <summary>
/// Root DTO for the complete configuration export.
/// </summary>
public class ConfigurationExportDto
{
    /// <summary>
    /// Export format version.
    /// </summary>
    public string Version { get; set; } = "1.0";

    /// <summary>
    /// Global application settings.
    /// </summary>
    public SettingsExportDto Settings { get; set; } = new();

    /// <summary>
    /// List of exported remote sessions.
    /// </summary>
    public List<SessionExportDto> Sessions { get; set; } = new();

    /// <summary>
    /// List of exported credentials.
    /// </summary>
    public List<CredentialExportDto> Credentials { get; set; } = new();
}

/// <summary>
/// Export DTO for global application settings.
/// </summary>
public class SettingsExportDto
{
    /// <summary>
    /// Selected theme name.
    /// </summary>
    public string Theme { get; set; } = "Dark";

    /// <summary>
    /// Connection timeout in seconds.
    /// </summary>
    public int ConnectionTimeout { get; set; } = 10;

    /// <summary>
    /// SSH specific global settings.
    /// </summary>
    public SshSettingsExportDto Ssh { get; set; } = new();
}

/// <summary>
/// Export DTO for global SSH terminal settings.
/// </summary>
public class SshSettingsExportDto
{
    /// <summary>
    /// Font family name.
    /// </summary>
    public string FontFamily { get; set; } = string.Empty;

    /// <summary>
    /// Font size in pixels.
    /// </summary>
    public int FontSize { get; set; }

    /// <summary>
    /// Terminal background color hex code.
    /// </summary>
    public string BackgroundColor { get; set; } = string.Empty;

    /// <summary>
    /// Terminal foreground color hex code.
    /// </summary>
    public string ForegroundColor { get; set; } = string.Empty;

    /// <summary>
    /// Dictionary of trusted host fingerprints.
    /// </summary>
    public Dictionary<string, string> KnownHosts { get; set; } = new();
}

/// <summary>
/// Export DTO for a remote session.
/// </summary>
public class SessionExportDto
{
    /// <summary>
    /// Unique identifier of the session.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Remote host address.
    /// </summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// Remote port.
    /// </summary>
    public int Port { get; set; }

    /// <summary>
    /// Connection protocol.
    /// </summary>
    public ProtocolType Protocol { get; set; }

    /// <summary>
    /// Identifier of the linked credential.
    /// </summary>
    public Guid? CredentialId { get; set; }

    /// <summary>
    /// Key of the associated icon.
    /// </summary>
    public string IconKey { get; set; } = string.Empty;

    /// <summary>
    /// Hierarchy folder path.
    /// </summary>
    public string FolderPath { get; set; } = string.Empty;

    /// <summary>
    /// Whether to use legacy connection mode.
    /// </summary>
    public bool UseLegacyMode { get; set; }

    /// <summary>
    /// Additional protocol-specific options.
    /// </summary>
    public Dictionary<string, string> Options { get; set; } = new();
}

/// <summary>
/// Export DTO for a credential.
/// </summary>
public class CredentialExportDto
{
    /// <summary>
    /// Unique identifier of the credential.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Authentication username.
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// Decrypted plaintext password (only exists in memory during export/import).
    /// </summary>
    public string? PlaintextPassword { get; set; }

    /// <summary>
    /// Protocols supported by this credential.
    /// </summary>
    public ProtocolType SupportedProtocols { get; set; }

    /// <summary>
    /// Key of the associated icon.
    /// </summary>
    public string IconKey { get; set; } = string.Empty;

    /// <summary>
    /// Filename of the bundled SSH private key.
    /// </summary>
    public string? PrivateKeyFileName { get; set; }
}
