using NexusTerm.Application.Interfaces;
using NexusTerm.Application.Services;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Application.UnitTests;

public class CommandLibrarySystemCommandOrderTests
{
    private sealed class InMemorySettingsRepository : ISettingsRepository
    {
        public AppSettings Settings { get; set; } = new();
        public int SaveCount { get; private set; }
        public AppSettings LoadSettings() => Settings;
        public void SaveSettings(AppSettings settings)
        {
            Settings = settings;
            SaveCount++;
        }
    }

    [Fact]
    public void MoveUpSystemCommand_ReordersAndPersistsAcrossInstances()
    {
        var repo = new InMemorySettingsRepository();
        var service = new CommandLibraryService(repo);
        var initial = service.GetSystemCommands();
        string firstId = initial[0].Id;
        string secondId = initial[1].Id;

        bool moved = service.MoveUpSystemCommand(secondId);

        Assert.True(moved);
        Assert.Equal(1, repo.SaveCount);
        Assert.Equal(secondId, repo.Settings.SystemCommandOrder[0]);
        Assert.Equal(firstId, repo.Settings.SystemCommandOrder[1]);

        var reloaded = new CommandLibraryService(repo).GetSystemCommands();
        Assert.Equal(secondId, reloaded[0].Id);
        Assert.Equal(firstId, reloaded[1].Id);
    }

    [Fact]
    public void MoveDownSystemCommand_ReordersAndPersistsAcrossInstances()
    {
        var repo = new InMemorySettingsRepository();
        var service = new CommandLibraryService(repo);
        var initial = service.GetSystemCommands();
        string firstId = initial[0].Id;
        string secondId = initial[1].Id;

        bool moved = service.MoveDownSystemCommand(firstId);

        Assert.True(moved);
        Assert.Equal(1, repo.SaveCount);
        Assert.Equal(secondId, repo.Settings.SystemCommandOrder[0]);
        Assert.Equal(firstId, repo.Settings.SystemCommandOrder[1]);

        var reloaded = new CommandLibraryService(repo).GetSystemCommands();
        Assert.Equal(secondId, reloaded[0].Id);
        Assert.Equal(firstId, reloaded[1].Id);
    }

    [Fact]
    public void MoveSystemCommand_AtBoundariesOrInvalidId_ReturnsFalseWithoutSaving()
    {
        var repo = new InMemorySettingsRepository();
        var service = new CommandLibraryService(repo);
        var initial = service.GetSystemCommands();

        Assert.False(service.MoveUpSystemCommand(initial[0].Id));
        Assert.False(service.MoveDownSystemCommand(initial[^1].Id));
        Assert.False(service.MoveUpSystemCommand("nonexistent_id"));
        Assert.False(service.MoveDownSystemCommand(""));
        Assert.Equal(0, repo.SaveCount);
    }

    [Fact]
    public void GetSystemCommands_WithPartialSystemCommandOrder_PlacesOrderedIdsFirst()
    {
        var repo = new InMemorySettingsRepository();
        var defaultCommands = new CommandLibraryService(repo).GetSystemCommands();
        string idA = defaultCommands[2].Id;
        string idB = defaultCommands[0].Id;

        repo.Settings.SystemCommandOrder = new List<string> { idA, idB, idA };

        var ordered = new CommandLibraryService(repo).GetSystemCommands();
        Assert.Equal(defaultCommands.Count, ordered.Count);
        Assert.Equal(idA, ordered[0].Id);
        Assert.Equal(idB, ordered[1].Id);
    }
}
