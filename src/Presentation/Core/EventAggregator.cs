using System;
using System.Collections.Generic;
using System.Linq;

namespace NexusTerm.Presentation.Core;

/// <summary>
/// A thread-safe, memory-leak-free implementation of <see cref="IEventAggregator"/> using WeakReferences.
/// </summary>
public sealed class EventAggregator : IEventAggregator
{
    private readonly object _lock = new();
    private readonly List<Subscription> _subscriptions = new();

    /// <inheritdoc />
    public void Publish<TMessage>(TMessage message)
    {
        List<Action<TMessage>> handlersToInvoke;

        lock (_lock)
        {
            // Clean up garbage collected subscribers
            _subscriptions.RemoveAll(s => !s.Subscriber.IsAlive);

            handlersToInvoke = _subscriptions
                .Where(s => s.MessageType == typeof(TMessage))
                .Select(s => s.Handler)
                .Cast<Action<TMessage>>()
                .ToList();
        }

        foreach (var handler in handlersToInvoke)
        {
            handler(message);
        }
    }

    /// <inheritdoc />
    public void Subscribe<TMessage>(object subscriber, Action<TMessage> handler)
    {
        if (subscriber == null)
        {
            throw new ArgumentNullException(nameof(subscriber));
        }

        if (handler == null)
        {
            throw new ArgumentNullException(nameof(handler));
        }

        lock (_lock)
        {
            _subscriptions.RemoveAll(s => !s.Subscriber.IsAlive);

            var exists = _subscriptions.Exists(s =>
                s.Subscriber.Target == subscriber &&
                s.MessageType == typeof(TMessage));

            if (!exists)
            {
                _subscriptions.Add(new Subscription(subscriber, typeof(TMessage), handler));
            }
        }
    }

    /// <inheritdoc />
    public void Unsubscribe<TMessage>(object subscriber)
    {
        if (subscriber == null)
        {
            return;
        }

        lock (_lock)
        {
            _subscriptions.RemoveAll(s =>
                !s.Subscriber.IsAlive ||
                (s.Subscriber.Target == subscriber && s.MessageType == typeof(TMessage)));
        }
    }

    /// <inheritdoc />
    public void Unsubscribe(object subscriber)
    {
        if (subscriber == null)
        {
            return;
        }

        lock (_lock)
        {
            _subscriptions.RemoveAll(s =>
                !s.Subscriber.IsAlive ||
                s.Subscriber.Target == subscriber);
        }
    }

    private sealed class Subscription
    {
        public WeakReference Subscriber { get; }
        public Type MessageType { get; }
        public object Handler { get; }

        public Subscription(object subscriber, Type messageType, object handler)
        {
            Subscriber = new WeakReference(subscriber);
            MessageType = messageType;
            Handler = handler;
        }
    }
}
