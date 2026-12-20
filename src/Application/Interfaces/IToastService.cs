using System;
using System.Collections.ObjectModel;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Specifies the type and visual representation of a toast notification.
/// </summary>
public enum ToastType
{
    /// <summary>
    /// Information level message.
    /// </summary>
    Information,

    /// <summary>
    /// Success confirmation message.
    /// </summary>
    Success,

    /// <summary>
    /// Warning message indicating a non-fatal issue.
    /// </summary>
    Warning,

    /// <summary>
    /// Error message indicating a failure.
    /// </summary>
    Error
}

/// <summary>
/// Represents a toast notification message.
/// </summary>
public sealed class ToastMessage
{
    /// <summary>
    /// Gets the unique identifier of the toast message.
    /// </summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>
    /// Gets the text content of the message.
    /// </summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>
    /// Gets the title of the toast message.
    /// </summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// Gets the severity/type of the toast.
    /// </summary>
    public ToastType Type { get; init; } = ToastType.Information;

    /// <summary>
    /// Gets the timestamp when the toast was created.
    /// </summary>
    public DateTime CreatedAt { get; } = DateTime.Now;
}

/// <summary>
/// Interface for toast notification services.
/// </summary>
public interface IToastService
{
    /// <summary>
    /// Gets the collection of active/currently displayed toast messages.
    /// </summary>
    ObservableCollection<ToastMessage> ActiveToasts { get; }

    /// <summary>
    /// Displays a toast message.
    /// </summary>
    /// <param name="message">The message body.</param>
    /// <param name="title">The message title.</param>
    /// <param name="type">The message severity type.</param>
    void Show(string message, string title = "", ToastType type = ToastType.Information);

    /// <summary>
    /// Displays a success toast message.
    /// </summary>
    /// <param name="message">The message body.</param>
    /// <param name="title">The message title.</param>
    void Success(string message, string title = "Succès");

    /// <summary>
    /// Displays an error toast message.
    /// </summary>
    /// <param name="message">The message body.</param>
    /// <param name="title">The message title.</param>
    void Error(string message, string title = "Erreur");

    /// <summary>
    /// Displays a warning toast message.
    /// </summary>
    /// <param name="message">The message body.</param>
    /// <param name="title">The message title.</param>
    void Warning(string message, string title = "Attention");

    /// <summary>
    /// Displays an informational toast message.
    /// </summary>
    /// <param name="message">The message body.</param>
    /// <param name="title">The message title.</param>
    void Information(string message, string title = "Info");

    /// <summary>
    /// Removes a toast message from the active collection.
    /// </summary>
    /// <param name="toast">The toast message to remove.</param>
    void Remove(ToastMessage toast);
}
