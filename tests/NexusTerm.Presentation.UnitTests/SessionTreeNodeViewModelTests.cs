using System;
using NexusTerm.Domain.Enums;
using NexusTerm.Presentation.ViewModels;
using Xunit;

namespace NexusTerm.Presentation.UnitTests;

public class SessionTreeNodeViewModelTests
{
    [Fact]
    public void FolderConstructor_InitializesFolderProperties()
    {
        var folder = new SessionTreeNodeViewModel("Production", "/Production");

        Assert.True(folder.IsFolder);
        Assert.False(folder.IsSession);
        Assert.Equal("Production", folder.Name);
        Assert.Equal("/Production", folder.FolderPath);
        Assert.Equal("folder:default", folder.IconKey);
        Assert.Empty(folder.Children);
        Assert.True(folder.IsVisible);
    }

    [Fact]
    public void SessionConstructor_InitializesSessionPropertiesAndConnectionInfo()
    {
        var id = Guid.NewGuid();
        var session = new SessionTreeNodeViewModel(id, "Web01", "server:linux", "10.0.0.5", ProtocolType.SSH, 22);

        Assert.False(session.IsFolder);
        Assert.True(session.IsSession);
        Assert.Equal(id, session.SessionId);
        Assert.Equal("Web01", session.Name);
        Assert.Equal("SSH : 10.0.0.5:22", session.ConnectionInfo);
    }

    [Fact]
    public void TabColorAndEnvironmentBadge_UpdateHasFlags()
    {
        var session = new SessionTreeNodeViewModel(Guid.NewGuid(), "DB", "server:db", "10.0.0.6", ProtocolType.SSH, 22);

        Assert.False(session.HasTabColor);
        Assert.False(session.HasEnvironmentBadge);

        session.TabColor = "#EF4444";
        session.EnvironmentBadge = "PROD";

        Assert.True(session.HasTabColor);
        Assert.True(session.HasEnvironmentBadge);
    }

    [Theory]
    [InlineData(ProtocolType.SSH)]
    [InlineData(ProtocolType.RDP)]
    [InlineData(ProtocolType.SFTP)]
    public void GetProtocolIconKey_ReturnsNonEmptyKey(ProtocolType protocol)
    {
        var key = SessionTreeNodeViewModel.GetProtocolIconKey(protocol);
        Assert.False(string.IsNullOrWhiteSpace(key));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Network")]
    [InlineData("Misc")]
    public void GetFolderIconKey_ReturnsNonEmptyKey(string folderName)
    {
        var key = SessionTreeNodeViewModel.GetFolderIconKey(folderName);
        Assert.False(string.IsNullOrWhiteSpace(key));
    }
}
