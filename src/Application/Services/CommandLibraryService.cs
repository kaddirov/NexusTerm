using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Services;

/// <summary>
/// Implements <see cref="ICommandLibraryService"/> managing system snippets and user-persisted snippets.
/// </summary>
public partial class CommandLibraryService : ICommandLibraryService
{
    private readonly ISettingsRepository _settingsRepository;
    private readonly List<CommandSnippet> _systemCommands;

    /// <summary>
    /// Initializes a new instance of <see cref="CommandLibraryService"/>.
    /// </summary>
    /// <param name="settingsRepository">The settings repository instance.</param>
    public CommandLibraryService(ISettingsRepository settingsRepository)
    {
        _settingsRepository = settingsRepository ?? throw new ArgumentNullException(nameof(settingsRepository));
        _systemCommands = InitializeSystemCommands();
    }

    /// <inheritdoc/>
    public IReadOnlyList<CommandSnippet> GetAllCommands()
    {
        var list = new List<CommandSnippet>(GetSystemCommands());
        list.AddRange(GetUserCommands());
        return list;
    }

    /// <inheritdoc/>
    public IReadOnlyList<CommandSnippet> GetSystemCommands()
    {
        var settings = _settingsRepository.LoadSettings();
        var order = settings.SystemCommandOrder;
        if (order == null || order.Count == 0)
        {
            return _systemCommands.AsReadOnly();
        }

        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < order.Count; i++)
        {
            if (!rank.ContainsKey(order[i]))
            {
                rank[order[i]] = i;
            }
        }

        return _systemCommands
            .Select((cmd, defaultIndex) => (cmd, sortKey: rank.TryGetValue(cmd.Id, out var r) ? r : order.Count + defaultIndex))
            .OrderBy(x => x.sortKey)
            .Select(x => x.cmd)
            .ToList()
            .AsReadOnly();
    }

    /// <inheritdoc/>
    public IReadOnlyList<CommandSnippet> GetUserCommands()
    {
        var settings = _settingsRepository.LoadSettings();
        return settings.UserCommands ?? new List<CommandSnippet>();
    }

    /// <inheritdoc/>
    public void AddUserCommand(CommandSnippet snippet)
    {
        if (snippet == null)
        {
            throw new ArgumentNullException(nameof(snippet));
        }

        snippet.IsSystem = false;
        if (string.IsNullOrWhiteSpace(snippet.Id))
        {
            snippet.Id = Guid.NewGuid().ToString();
        }

        var settings = _settingsRepository.LoadSettings();
        settings.UserCommands ??= new List<CommandSnippet>();
        settings.UserCommands.Add(snippet);
        _settingsRepository.SaveSettings(settings);
    }

    /// <inheritdoc/>
    public void UpdateUserCommand(CommandSnippet snippet)
    {
        if (snippet == null)
        {
            throw new ArgumentNullException(nameof(snippet));
        }

        var settings = _settingsRepository.LoadSettings();
        if (settings.UserCommands == null)
        {
            return;
        }

        var existing = settings.UserCommands.Find(c => c.Id == snippet.Id);
        if (existing != null && !existing.IsSystem)
        {
            existing.Title = snippet.Title;
            existing.CommandText = snippet.CommandText;
            existing.Category = snippet.Category;
            existing.Description = snippet.Description;
            _settingsRepository.SaveSettings(settings);
        }
    }

    /// <inheritdoc/>
    public void DeleteUserCommand(string id)
    {
        var settings = _settingsRepository.LoadSettings();
        if (settings.UserCommands == null)
        {
            return;
        }

        var count = settings.UserCommands.RemoveAll(c => c.Id == id && !c.IsSystem);
        if (count > 0)
        {
            _settingsRepository.SaveSettings(settings);
        }
    }

    /// <inheritdoc/>
    public bool MoveUpUserCommand(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        var settings = _settingsRepository.LoadSettings();
        if (settings.UserCommands == null || settings.UserCommands.Count <= 1)
        {
            return false;
        }

        int index = settings.UserCommands.FindIndex(c => c.Id == id && !c.IsSystem);
        if (index <= 0)
        {
            return false;
        }

        var item = settings.UserCommands[index];
        settings.UserCommands.RemoveAt(index);
        settings.UserCommands.Insert(index - 1, item);
        _settingsRepository.SaveSettings(settings);
        return true;
    }

    /// <inheritdoc/>
    public bool MoveDownUserCommand(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        var settings = _settingsRepository.LoadSettings();
        if (settings.UserCommands == null || settings.UserCommands.Count <= 1)
        {
            return false;
        }

        int index = settings.UserCommands.FindIndex(c => c.Id == id && !c.IsSystem);
        if (index < 0 || index >= settings.UserCommands.Count - 1)
        {
            return false;
        }

        var item = settings.UserCommands[index];
        settings.UserCommands.RemoveAt(index);
        settings.UserCommands.Insert(index + 1, item);
        _settingsRepository.SaveSettings(settings);
        return true;
    }

    /// <inheritdoc/>
    public bool MoveUpSystemCommand(string id) => MoveSystemCommand(id, -1);

    /// <inheritdoc/>
    public bool MoveDownSystemCommand(string id) => MoveSystemCommand(id, 1);

    private bool MoveSystemCommand(string id, int delta)
    {
        if (string.IsNullOrWhiteSpace(id) || _systemCommands.Count <= 1)
        {
            return false;
        }

        var orderedIds = GetSystemCommands().Select(c => c.Id).ToList();
        int index = orderedIds.IndexOf(id);
        int targetIndex = index + delta;
        if (index < 0 || targetIndex < 0 || targetIndex >= orderedIds.Count)
        {
            return false;
        }

        var item = orderedIds[index];
        orderedIds.RemoveAt(index);
        orderedIds.Insert(targetIndex, item);

        var settings = _settingsRepository.LoadSettings();
        settings.SystemCommandOrder = orderedIds;
        _settingsRepository.SaveSettings(settings);
        return true;
    }

}
