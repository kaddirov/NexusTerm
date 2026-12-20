// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: ICrashLogger.cs
// Layer: Application
// Responsibility: Defines contract for critical error logging.
// =====================================================================

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Interface for logging critical application crashes and unhandled exceptions.
/// </summary>
public interface ICrashLogger
{
    /// <summary>
    /// Logs an exception to persistent storage (e.g., file).
    /// </summary>
    /// <param name="ex">The exception to log.</param>
    /// <param name="context">The context where the exception occurred (e.g., "Dispatcher", "AppDomain").</param>
    /// <returns>The path to the created log file, or null if logging failed.</returns>
    Task<string?> LogCrashAsync(Exception ex, string context = "Global");
    
    /// <summary>
    /// Logs an exception to persistent storage synchronously.
    /// </summary>
    /// <param name="ex">The exception to log.</param>
    /// <param name="context">The context where the exception occurred (e.g., "Dispatcher", "AppDomain").</param>
    /// <returns>The path to the created log file, or null if logging failed.</returns>
    string? LogCrash(Exception ex, string context = "Global");
    
    /// <summary>
    /// Logs detailed info for debugging purposes (e.g. connection states).
    /// </summary>
    void LogInfo(string message, string category = "Info");
}
