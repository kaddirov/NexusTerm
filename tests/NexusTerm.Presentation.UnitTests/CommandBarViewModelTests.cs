using System;
using System.Collections.Generic;
using System.Linq;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.ViewModels;
using Xunit;

namespace NexusTerm.Presentation.UnitTests;

public class CommandBarViewModelTests
{
    private sealed class FakeCommandHistoryRepository : ICommandHistoryRepository
    {
        public Dictionary<string, List<string>> Data { get; } = new(StringComparer.OrdinalIgnoreCase);
        public int SaveCount { get; private set; }

        public Dictionary<string, List<string>> Load()
        {
            var copy = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in Data)
            {
                copy[kv.Key] = new List<string>(kv.Value);
            }
            return copy;
        }

        public void Save(IDictionary<string, List<string>> historyByProfile)
        {
            SaveCount++;
            Data.Clear();
            foreach (var kv in historyByProfile)
            {
                Data[kv.Key] = new List<string>(kv.Value);
            }
        }
    }

    private static CommandBarViewModel CreateVm(
        FakeCommandHistoryRepository? repo = null,
        Func<string, int>? broadcastInput = null,
        Action? onTargetCountChanged = null)
    {
        repo ??= new FakeCommandHistoryRepository();
        broadcastInput ??= _ => 0;
        onTargetCountChanged ??= () => { };
        return new CommandBarViewModel(
            repo,
            () => null,
            broadcastInput,
            onTargetCountChanged);
    }

    [Fact]
    public void ToggleCommandBarCommand_TogglesOpenAndVisibility()
    {
        var vm = CreateVm();
        Assert.False(vm.IsCommandBarOpen);
        Assert.False(vm.IsCommandBarVisible);

        vm.ToggleCommandBarCommand.Execute(null);
        Assert.True(vm.IsCommandBarOpen);
        Assert.True(vm.IsCommandBarVisible);

        vm.ToggleCommandBarCommand.Execute(null);
        Assert.False(vm.IsCommandBarOpen);
        Assert.False(vm.IsCommandBarVisible);
    }

    [Fact]
    public void ToggleBroadcastCommand_EnablesBroadcastAndClosesCommandBar()
    {
        int targetCountChanged = 0;
        var vm = CreateVm(onTargetCountChanged: () => targetCountChanged++);
        vm.IsCommandBarOpen = true;

        vm.ToggleBroadcastCommand.Execute(null);

        Assert.True(vm.IsBroadcastEnabled);
        Assert.False(vm.IsCommandBarOpen);
        Assert.True(vm.IsCommandBarVisible);
        Assert.True(targetCountChanged > 0);
    }

    [Fact]
    public void SendBroadcastCommand_WhenTextPresent_BroadcastsAndRecordsHistory()
    {
        var repo = new FakeCommandHistoryRepository();
        string? sent = null;
        var vm = CreateVm(repo: repo, broadcastInput: cmd =>
        {
            sent = cmd;
            return 2;
        });

        vm.IsBroadcastEnabled = true;
        vm.BroadcastCommandText = "uptime";
        vm.SendBroadcastCommand.Execute(null);

        Assert.NotNull(sent);
        Assert.Equal(string.Empty, vm.BroadcastCommandText);
    }

    [Fact]
    public void SendBroadcastCommand_WhenEmpty_DoesNotBroadcast()
    {
        string? sent = null;
        var vm = CreateVm(broadcastInput: cmd => { sent = cmd; return 1; });
        vm.IsBroadcastEnabled = true;
        vm.BroadcastCommandText = "   ";
        vm.SendBroadcastCommand.Execute(null);
        Assert.Null(sent);
    }


    [Fact]
    public void ClearHistory_SpecificProfile_OnlyClearsThatProfile()
    {
        var repo = new FakeCommandHistoryRepository();
        var vm = CreateVm(repo: repo);

        vm.RecordTerminalCommand("debian", "ls -la");
        vm.RecordTerminalCommand("cisco", "show version");

        vm.ClearHistory("debian");

        var snapshot = vm.GetHistorySnapshot();
        Assert.False(snapshot.ContainsKey("debian"));
        Assert.True(snapshot.ContainsKey("cisco"));
    }

    [Fact]
    public void UpdateCommandSuggestions_WhenCommandBarOpen_PopulatesSuggestions()
    {
        var vm = CreateVm();
        vm.IsCommandBarOpen = true;
        vm.BroadcastCommandText = "df";

        Assert.True(vm.IsSuggestionsOpen);
        Assert.NotEmpty(vm.Suggestions);
        Assert.Contains(vm.Suggestions, s => s.Command.Contains("df", StringComparison.OrdinalIgnoreCase));

        vm.DismissSuggestionsCommand.Execute(null);
        Assert.False(vm.IsSuggestionsOpen);
    }
}
