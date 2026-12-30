using NexusTerm.Domain.Exceptions;

namespace NexusTerm.Domain.Models;

/// <summary>
/// Type of SSH port forwarding tunnel.
/// </summary>
public enum SshTunnelType
{
    Local,
    Remote,
    DynamicSocks
}

/// <summary>
/// Configuration for an SSH port forwarding tunnel (Local, Remote, or Dynamic SOCKS).
/// </summary>
public sealed class SshTunnelConfig
{
    public string Name { get; set; } = string.Empty;
    public SshTunnelType Type { get; set; } = SshTunnelType.Local;
    public string BindAddress { get; set; } = "127.0.0.1";
    public int LocalPort { get; set; }
    public string RemoteHost { get; set; } = "127.0.0.1";
    public int RemotePort { get; set; }
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Validates the tunnel configuration.
    /// </summary>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(BindAddress))
        {
            throw new DomainValidationException("Tunnel bind address cannot be empty.");
        }

        if (LocalPort is < 1 or > 65535)
        {
            throw new DomainValidationException($"Tunnel local port must be between 1 and 65535 (got {LocalPort}).");
        }

        if (Type != SshTunnelType.DynamicSocks)
        {
            if (string.IsNullOrWhiteSpace(RemoteHost))
            {
                throw new DomainValidationException("Tunnel remote host cannot be empty for Local/Remote forwarding.");
            }

            if (RemotePort is < 1 or > 65535)
            {
                throw new DomainValidationException($"Tunnel remote port must be between 1 and 65535 (got {RemotePort}).");
            }
        }
    }
}
