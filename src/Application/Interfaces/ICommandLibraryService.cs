using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Service managing built-in system command snippets and user-defined custom snippets.
/// </summary>
public interface ICommandLibraryService
{
    /// <summary>
    /// Returns all system commands (read-only) and user custom commands.
    /// </summary>
    IReadOnlyList<CommandSnippet> GetAllCommands();

    /// <summary>
    /// Returns system built-in predefined commands.
    /// </summary>
    IReadOnlyList<CommandSnippet> GetSystemCommands();

    /// <summary>
    /// Returns user-defined custom commands.
    /// </summary>
    IReadOnlyList<CommandSnippet> GetUserCommands();

    /// <summary>
    /// Adds a new user command.
    /// </summary>
    void AddUserCommand(CommandSnippet snippet);

    /// <summary>
    /// Updates an existing user command.
    /// </summary>
    void UpdateUserCommand(CommandSnippet snippet);

    /// <summary>
    /// Deletes a user command by id.
    /// </summary>
    void DeleteUserCommand(string id);

    /// <summary>
    /// Moves a user command up by one position in the custom commands list.
    /// </summary>
    bool MoveUpUserCommand(string id);

    /// <summary>
    /// Moves a user command down by one position in the custom commands list.
    /// </summary>
    bool MoveDownUserCommand(string id);

    /// <summary>
    /// Moves a system command up by one position in the persisted system command order.
    /// </summary>
    bool MoveUpSystemCommand(string id);

    /// <summary>
    /// Moves a system command down by one position in the persisted system command order.
    /// </summary>
    bool MoveDownSystemCommand(string id);
}
