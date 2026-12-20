using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public class CommandLibraryServiceTests
{
    private sealed class FakeSettingsRepository : ISettingsRepository
    {
        public AppSettings CurrentSettings { get; set; } = new();
        public int SaveCallCount { get; private set; }

        public AppSettings LoadSettings() => CurrentSettings;

        public void SaveSettings(AppSettings settings)
        {
            CurrentSettings = settings;
            SaveCallCount++;
        }
    }

    [Fact]
    public void GetSystemCommands_ReturnsPredefinedCommands()
    {
        var repo = new FakeSettingsRepository();
        var service = new CommandLibraryService(repo);

        var systemCommands = service.GetSystemCommands();

        Assert.NotEmpty(systemCommands);
        Assert.All(systemCommands, cmd => Assert.True(cmd.IsSystem));
        Assert.Contains(systemCommands, c => c.Title.Contains("Ressources système"));
    }

    [Fact]
    public void AddUserCommand_PersistsAndFlagsAsNotSystem()
    {
        var repo = new FakeSettingsRepository();
        var service = new CommandLibraryService(repo);

        var newCmd = new CommandSnippet
        {
            Title = "Custom Backup",
            CommandText = "tar -czvf backup.tar.gz /var/www",
            Category = "Personnel"
        };

        service.AddUserCommand(newCmd);

        Assert.Equal(1, repo.SaveCallCount);
        Assert.NotNull(repo.CurrentSettings.UserCommands);
        var saved = repo.CurrentSettings.UserCommands.Find(c => c.Title == "Custom Backup");
        Assert.NotNull(saved);
        Assert.False(saved!.IsSystem);
        Assert.False(string.IsNullOrWhiteSpace(saved.Id));
    }

    [Fact]
    public void DeleteUserCommand_RemovesOnlyUserCommands()
    {
        var repo = new FakeSettingsRepository();
        repo.CurrentSettings.UserCommands = new List<CommandSnippet>
        {
            new() { Id = "user_123", Title = "Custom Cleanup", CommandText = "rm -rf /tmp/test", IsSystem = false }
        };
        var service = new CommandLibraryService(repo);

        service.DeleteUserCommand("user_123");

        Assert.Equal(1, repo.SaveCallCount);
        Assert.Empty(repo.CurrentSettings.UserCommands);
    }

    [Fact]
    public void UpdateUserCommand_UpdatesExistingUserCommand()
    {
        var repo = new FakeSettingsRepository();
        repo.CurrentSettings.UserCommands = new List<CommandSnippet>
        {
            new() { Id = "user_456", Title = "Old Title", CommandText = "echo old", Category = "General", IsSystem = false }
        };
        var service = new CommandLibraryService(repo);

        service.UpdateUserCommand(new CommandSnippet
        {
            Id = "user_456",
            Title = "New Title",
            CommandText = "echo new",
            Category = "Scripts"
        });

        Assert.Equal(1, repo.SaveCallCount);
        var updated = repo.CurrentSettings.UserCommands.Find(c => c.Id == "user_456");
        Assert.NotNull(updated);
        Assert.Equal("New Title", updated!.Title);
        Assert.Equal("echo new", updated.CommandText);
        Assert.Equal("Scripts", updated.Category);
    }
}
