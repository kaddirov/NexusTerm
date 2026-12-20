using System.Collections.Generic;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class SessionTests
{
    private static Session CreateSession(string host, int port = 22)
        => new("My Session", host, port, ProtocolType.SSH);

    [Theory]
    [InlineData("example.com")]
    [InlineData("my-host.local")]
    [InlineData("192.168.1.1")]
    [InlineData("localhost")]
    // IPv6 bare forms
    [InlineData("::1")]
    [InlineData("2001:db8::1")]
    [InlineData("2001:0db8:85a3:0000:0000:8a2e:0370:7334")]
    // IPv6 bracketed form
    [InlineData("[::1]")]
    [InlineData("[2001:db8::1]")]
    public void Constructor_WithValidHost_AcceptsHost(string host)
    {
        var session = CreateSession(host);
        Assert.Equal(host.Trim(), session.Host);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("host with space")]
    [InlineData("host;rm -rf")]     // injection attempt
    [InlineData("not a host!")]
    public void Constructor_WithInvalidHost_ThrowsValidationException(string host)
    {
        Assert.Throws<DomainValidationException>(() => CreateSession(host));
    }

#pragma warning disable CS0618 // Type or member is obsolete
    [Fact]
    public void UpdateDetails_AcceptsIpv6Host()
    {
        var session = CreateSession("old.example.com");

        session.UpdateDetails("My Session", "[2001:db8::42]", 22,
            credentialId: null, iconKey: "internal:connection", useLegacyMode: false);

        Assert.Equal("[2001:db8::42]", session.Host);
    }

    [Fact]
    public void UpdateDetails_WithInvalidHost_ThrowsAndKeepsPreviousHost()
    {
        var session = CreateSession("valid.example.com");

        Assert.Throws<DomainValidationException>(() =>
            session.UpdateDetails("My Session", "bad host!", 22,
                credentialId: null, iconKey: "internal:connection", useLegacyMode: false));

        Assert.Equal("valid.example.com", session.Host); // unchanged after failed update
    }
#pragma warning restore CS0618

    [Fact]
    public void Constructor_CopiesOptions_Defensively()
    {
        var options = new Dictionary<string, string> { ["Key"] = "Value" };
        var session = new Session("S", "h.example.com", 22, ProtocolType.SSH, options: options);

        options["Key"] = "Mutated";

        Assert.Equal("Value", session.Options["Key"]);
    }

    [Fact]
    public void WithDetails_ReturnsNewInstance_WithoutMutatingOriginal()
    {
        var original = CreateSession("orig.example.com");

        var updated = original.WithDetails("New Name", "updated.example.com", 2222,
            credentialId: null, iconKey: "icon:custom", useLegacyMode: true);

        Assert.Equal("orig.example.com", original.Host);
        Assert.Equal("updated.example.com", updated.Host);
        Assert.Equal(original.Id, updated.Id);
        Assert.Equal("New Name", updated.Name);
        Assert.Equal(2222, updated.Port);
        Assert.NotSame(original, updated);
    }

    [Fact]
    public void WithFolderPath_ReturnsNewInstance_WithNewFolderPath()
    {
        var original = CreateSession("orig.example.com");

        var updated = original.WithFolderPath("Servers/Production");

        Assert.Equal(string.Empty, original.FolderPath);
        Assert.Equal("Servers/Production", updated.FolderPath);
        Assert.Equal(original.Id, updated.Id);
        Assert.NotSame(original, updated);
    }

    [Fact]
    public void WithIconKey_ReturnsNewInstance_WithNewIconKey()
    {
        var original = CreateSession("orig.example.com");

        var updated = original.WithIconKey("icon:server");

        Assert.Equal("internal:connection", original.IconKey);
        Assert.Equal("icon:server", updated.IconKey);
        Assert.Equal(original.Id, updated.Id);
        Assert.NotSame(original, updated);
    }

    [Fact]
    public void WithLastConnected_ReturnsNewInstance_WithUpdatedTimestamp()
    {
        var original = CreateSession("orig.example.com");
        var now = DateTime.UtcNow;

        var updated = original.WithLastConnected(now);

        Assert.Null(original.LastConnectedAt);
        Assert.Equal(now, updated.LastConnectedAt);
        Assert.Equal(original.Id, updated.Id);
        Assert.NotSame(original, updated);
    }
}
