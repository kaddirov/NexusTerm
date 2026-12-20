using System.Collections.Generic;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class SessionTemplateTests
{
    [Fact]
    public void Constructor_WithValidParameters_InitializesCorrectly()
    {
        var options = new Dictionary<string, string> { ["KeepAlive"] = "true" };
        var template = new SessionTemplate(
            "Production SSH Profile",
            ProtocolType.SSH,
            22,
            description: "Production servers",
            useLegacyMode: false,
            iconKey: "server:linux",
            defaultOptions: options);

        Assert.Equal("Production SSH Profile", template.Name);
        Assert.Equal(ProtocolType.SSH, template.Protocol);
        Assert.Equal(22, template.DefaultPort);
        Assert.Equal("Production servers", template.Description);
        Assert.False(template.UseLegacyMode);
        Assert.Equal("server:linux", template.IconKey);
        Assert.Equal("true", template.DefaultOptions["KeepAlive"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WithEmptyName_ThrowsValidationException(string name)
    {
        Assert.Throws<DomainValidationException>(() =>
            new SessionTemplate(name, ProtocolType.SSH, 22));
    }

    [Fact]
    public void Constructor_WithProtocolNone_ThrowsValidationException()
    {
        Assert.Throws<DomainValidationException>(() =>
            new SessionTemplate("Template", ProtocolType.None, 22));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(70000)]
    public void Constructor_WithInvalidPort_ThrowsValidationException(int port)
    {
        Assert.Throws<DomainValidationException>(() =>
            new SessionTemplate("Template", ProtocolType.SSH, port));
    }

    [Fact]
    public void CreateSession_UsesTemplateDefaults()
    {
        var template = SessionTemplate.LegacySsh;
        var session = template.CreateSession("Legacy Switch", "192.168.1.254", folderPath: "Network/Switches");

        Assert.Equal("Legacy Switch", session.Name);
        Assert.Equal("192.168.1.254", session.Host);
        Assert.Equal(22, session.Port);
        Assert.Equal(ProtocolType.SSH, session.Protocol);
        Assert.True(session.UseLegacyMode);
        Assert.Equal("Network/Switches", session.FolderPath);
    }

    [Fact]
    public void CreateSession_AllowsOverrides()
    {
        var template = SessionTemplate.StandardSsh;
        var session = template.CreateSession(
            "Custom SSH",
            "jump.example.com",
            overridePort: 2222,
            additionalOptions: new Dictionary<string, string> { ["CustomKey"] = "Val" });

        Assert.Equal("Custom SSH", session.Name);
        Assert.Equal("jump.example.com", session.Host);
        Assert.Equal(2222, session.Port);
        Assert.Equal("Val", session.Options["CustomKey"]);
    }
}
