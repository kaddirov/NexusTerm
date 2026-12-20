using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class SshTunnelConfigTests
{
    [Fact]
    public void Validate_ValidLocalTunnel_DoesNotThrow()
    {
        var tunnel = new SshTunnelConfig
        {
            Name = "Postgres",
            Type = SshTunnelType.Local,
            BindAddress = "127.0.0.1",
            LocalPort = 5432,
            RemoteHost = "10.0.0.10",
            RemotePort = 5432
        };

        var ex = Record.Exception(() => tunnel.Validate());
        Assert.Null(ex);
    }

    [Fact]
    public void Validate_ValidDynamicSocksTunnel_DoesNotThrowWithoutRemoteHost()
    {
        var tunnel = new SshTunnelConfig
        {
            Name = "SOCKS5",
            Type = SshTunnelType.DynamicSocks,
            BindAddress = "127.0.0.1",
            LocalPort = 1080,
            RemoteHost = string.Empty,
            RemotePort = 0
        };

        var ex = Record.Exception(() => tunnel.Validate());
        Assert.Null(ex);
    }

    [Fact]
    public void Validate_InvalidLocalPort_ThrowsDomainValidationException()
    {
        var tunnel = new SshTunnelConfig
        {
            Type = SshTunnelType.Local,
            LocalPort = 70000,
            RemoteHost = "10.0.0.10",
            RemotePort = 80
        };

        Assert.Throws<DomainValidationException>(() => tunnel.Validate());
    }

    [Fact]
    public void Validate_LocalTunnelMissingRemoteHost_ThrowsDomainValidationException()
    {
        var tunnel = new SshTunnelConfig
        {
            Type = SshTunnelType.Local,
            LocalPort = 8080,
            RemoteHost = "",
            RemotePort = 80
        };

        Assert.Throws<DomainValidationException>(() => tunnel.Validate());
    }
}
