using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Application.UnitTests;

public class CommandLibraryServiceTests
{
    private sealed class InMemorySettingsRepository : ISettingsRepository
    {
        public AppSettings Settings { get; set; } = new();
        public AppSettings LoadSettings() => Settings;
        public void SaveSettings(AppSettings settings) => Settings = settings;
    }

    [Fact]
    public void AddUpdateDeleteAndReorderUserCommands_WorksCorrectly()
    {
        var repo = new InMemorySettingsRepository();
        var service = new CommandLibraryService(repo);

        var cmd1 = new CommandSnippet { Id = "u1", Title = "First", CommandText = "ls -la", Category = "Custom" };
        var cmd2 = new CommandSnippet { Id = "u2", Title = "Second", CommandText = "pwd", Category = "Custom" };

        service.AddUserCommand(cmd1);
        service.AddUserCommand(cmd2);
        Assert.Equal(2, service.GetUserCommands().Count);

        cmd1.Title = "First Updated";
        service.UpdateUserCommand(cmd1);
        Assert.Equal("First Updated", service.GetUserCommands()[0].Title);

        Assert.True(service.MoveUpUserCommand("u2"));
        Assert.Equal("u2", service.GetUserCommands()[0].Id);

        Assert.True(service.MoveDownUserCommand("u2"));
        Assert.Equal("u1", service.GetUserCommands()[0].Id);

        service.DeleteUserCommand("u1");
        Assert.Single(service.GetUserCommands());
        Assert.Equal("u2", service.GetUserCommands()[0].Id);
    }

    [Fact]
    public void GetAllCommands_IncludesSystemAndUserCommands()
    {
        var repo = new InMemorySettingsRepository();
        var service = new CommandLibraryService(repo);
        int systemCount = service.GetSystemCommands().Count;

        service.AddUserCommand(new CommandSnippet { Id = "u1", Title = "Custom", CommandText = "echo hi", Category = "Custom" });

        Assert.True(systemCount > 0);
        Assert.Equal(systemCount + 1, service.GetAllCommands().Count);
    }
}
