using System;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Records raw terminal output to a UTF-8 transcript log file with ANSI escape sequences stripped.
/// </summary>
public interface ISessionOutputLogger : IDisposable
{
    /// <summary>
    /// Gets a value indicating whether output is currently being recorded to a file.
    /// </summary>
    bool IsRecording { get; }

    /// <summary>
    /// Gets the full path to the active log file, or <c>null</c> when not recording.
    /// </summary>
    string? CurrentFilePath { get; }

    /// <summary>
    /// Starts recording terminal output to a new UTF-8 transcript file and returns the created file path.
    /// </summary>
    /// <param name="sessionName">Display name of the session.</param>
    /// <param name="host">Optional host or endpoint name included in the filename and header.</param>
    /// <param name="outputDirectory">Optional target directory. Defaults to the application SessionLogs folder.</param>
    /// <returns>The full path to the transcript log file.</returns>
    string Start(string sessionName, string? host = null, string? outputDirectory = null);

    /// <summary>
    /// Strips ANSI/CSI/OSC escape sequences from <paramref name="rawData"/> and appends the text to the log file.
    /// </summary>
    /// <param name="rawData">Raw terminal output data.</param>
    void Append(string rawData);

    /// <summary>
    /// Flushes any buffered output and closes the active transcript file.
    /// </summary>
    void Stop();
}
