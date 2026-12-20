using System;

namespace NexusTerm.Presentation.Core;

/// <summary>
/// Defines a central hub for publishing and subscribing to decoupled events.
/// </summary>
public interface IEventAggregator
{
    /// <summary>
    /// Publishes a message/event to all subscribers.
    /// </summary>
    void Publish<TMessage>(TMessage message);

    /// <summary>
    /// Subscribes a subscriber to a message type with a specific handler.
    /// </summary>
    void Subscribe<TMessage>(object subscriber, Action<TMessage> handler);

    /// <summary>
    /// Unsubscribes a subscriber from a specific message type.
    /// </summary>
    void Unsubscribe<TMessage>(object subscriber);

    /// <summary>
    /// Unsubscribes a subscriber from all message types.
    /// </summary>
    void Unsubscribe(object subscriber);
}
