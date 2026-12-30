namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Persists per-OS-profile MRU command history.
/// </summary>
public interface ICommandHistoryRepository
{
    /// <summary>Loads command history grouped by normalized OS profile.</summary>
    Dictionary<string, List<string>> Load();

    /// <summary>Saves command history grouped by normalized OS profile.</summary>
    void Save(IDictionary<string, List<string>> historyByProfile);
}
