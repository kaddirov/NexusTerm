using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Models;
using NexusTerm.Presentation.ViewModels;
using Xunit;

namespace NexusTerm.Presentation.UnitTests;

public class IconPickerViewModelTests
{
    private sealed class FakeIconService : IIconService
    {
        public Task<IEnumerable<string>> GetAvailableIconsAsync() =>
            Task.FromResult<IEnumerable<string>>(new[] { "server:linux", "server:windows", "network:router" });

        public Task<string> GetIconPathAsync(string iconKey) => Task.FromResult(string.Empty);
        public Task<string> RegisterUserIconAsync(string sourceFilePath) => throw new NotImplementedException();
        public Task DeleteUserIconAsync(string iconKey) => Task.CompletedTask;
        public Task<string> RenameUserIconAsync(string iconKey, string newName) => Task.FromResult(iconKey);
    }

    private sealed class FakeSessionRepository : ISessionRepository
    {
        public List<Session> Sessions { get; } = new();

        public Task<IEnumerable<Session>> GetAllAsync(bool decryptOptions = true) =>
            Task.FromResult<IEnumerable<Session>>(Sessions);
        public Task<Session?> GetByIdAsync(Guid id) => Task.FromResult(Sessions.Find(s => s.Id == id));
        public Task SaveAsync(Session session) => Task.CompletedTask;
        public Task DeleteAsync(Guid id) => Task.CompletedTask;
    }

    [Fact]
    public async Task InitializeAsync_PopulatesCategoriesAndIcons()
    {
        var vm = new IconPickerViewModel(new FakeIconService(), new FakeSessionRepository());

        await vm.InitializeAsync();

        Assert.NotEmpty(vm.AllIcons);
        Assert.Contains("Custom", vm.Categories);
        Assert.Contains("All", vm.Categories);
        vm.SelectedCategory = "All";
        Assert.NotEmpty(vm.FilteredIcons);
    }

    [Fact]
    public async Task FilterByCategoryAndSearchText_FiltersIconsCorrectly()
    {
        var vm = new IconPickerViewModel(new FakeIconService(), new FakeSessionRepository());
        await vm.InitializeAsync();

        var firstIcon = vm.AllIcons[0];
        vm.FilterByCategoryCommand.Execute(firstIcon.Category);
        Assert.Equal(firstIcon.Category, vm.SelectedCategory);
        Assert.All(vm.FilteredIcons, i => Assert.Equal(firstIcon.Category, i.Category));

        vm.SearchText = firstIcon.DisplayName;
        Assert.Contains(vm.FilteredIcons, i => i.Key == firstIcon.Key);
    }

    [Fact]
    public async Task SelectedIconKey_UpdatesOkCommandAndItemSelection()
    {
        var vm = new IconPickerViewModel(new FakeIconService(), new FakeSessionRepository());
        await vm.InitializeAsync();

        Assert.False(vm.OkCommand.CanExecute(null));

        var targetKey = vm.AllIcons[0].Key;
        vm.SelectedIconKey = targetKey;

        Assert.True(vm.OkCommand.CanExecute(null));
        Assert.True(vm.AllIcons[0].IsSelected);
    }

    [Fact]
    public void SelectCommand_And_CancelCommand_RaiseCloseRequested()
    {
        var vm = new IconPickerViewModel(new FakeIconService(), new FakeSessionRepository());
        bool? closedResult = null;
        vm.CloseRequested += res => closedResult = res;

        vm.SelectCommand.Execute("server:linux");
        Assert.True(closedResult);
        Assert.Equal("server:linux", vm.SelectedIconKey);

        vm.CancelCommand.Execute(null);
        Assert.False(closedResult);
    }

    [Fact]
    public async Task IsIconInUseAsync_ReturnsTrueOnlyWhenSessionUsesIcon()
    {
        var repo = new FakeSessionRepository();
        repo.Sessions.Add(new Session("Prod", "10.0.0.1", 22, ProtocolType.SSH, iconKey: "server:linux"));
        var vm = new IconPickerViewModel(new FakeIconService(), repo);

        Assert.True(await vm.IsIconInUseAsync("server:linux"));
        Assert.False(await vm.IsIconInUseAsync("network:router"));
    }
}
