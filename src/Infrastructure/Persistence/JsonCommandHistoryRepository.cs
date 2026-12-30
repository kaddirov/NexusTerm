using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Common;
using NexusTerm.Domain.Models;

namespace NexusTerm.Infrastructure.Persistence;

/// <summary>
/// JSON-file implementation of <see cref="ICommandHistoryRepository"/>.
/// Delegates sanitization and secret redaction to <see cref="CommandHistoryHelper"/>.
/// </summary>
public sealed class JsonCommandHistoryRepository : ICommandHistoryRepository
{
    private readonly string _filePath;

    /// <summary>Initializes a new instance using the default <c>command_history.json</c> path.</summary>
    public JsonCommandHistoryRepository()
        : this(Path.Combine(AppDataPaths.BaseDataDirectory, "command_history.json"))
    {
    }

    /// <summary>Initializes a new instance using a custom file path.</summary>
    public JsonCommandHistoryRepository(string filePath)
    {
        _filePath = filePath;
    }

    /// <inheritdoc />
    public Dictionary<string, List<string>> Load()
        => CommandHistoryHelper.LoadHistoryFromFile(_filePath);

    /// <inheritdoc />
    public void Save(IDictionary<string, List<string>> historyByProfile)
        => CommandHistoryHelper.SaveHistoryToFile(_filePath, historyByProfile);
}
