namespace NeuroGuard.Core.Messaging;

/// <summary>
/// Thread-safe <see cref="IMessageBus"/>. Handlers are snapshotted under a lock and invoked outside it,
/// so a handler may publish or (un)subscribe without deadlocking. A throwing handler is reported through
/// <see cref="HandlerFailed"/> and does not stop the others.
/// </summary>
public sealed class MessageBus : IMessageBus
{
    private sealed record Subscription(Type MessageType, Delegate Handler, Action<IMessage> Invoke);

    private readonly object _gate = new();
    private readonly List<Subscription> _subscriptions = new();

    /// <inheritdoc />
    public event Action<Exception, IMessage>? HandlerFailed;

    /// <inheritdoc />
    public void Publish<T>(T message) where T : IMessage
    {
        ArgumentNullException.ThrowIfNull(message);
        Subscription[] targets;
        lock (_gate)
        {
            // Match on the runtime type so base-type/interface subscribers see every derived message.
            targets = _subscriptions.Where(s => s.MessageType.IsInstanceOfType(message)).ToArray();
        }

        foreach (var target in targets)
        {
            try
            {
                target.Invoke(message);
            }
            catch (Exception ex)
            {
                HandlerFailed?.Invoke(ex, message);
            }
        }
    }

    /// <inheritdoc />
    public IDisposable Subscribe<T>(Action<T> handler) where T : IMessage
    {
        ArgumentNullException.ThrowIfNull(handler);
        var subscription = new Subscription(typeof(T), handler, m => handler((T)m));
        lock (_gate) _subscriptions.Add(subscription);
        return new Token(() => { lock (_gate) _subscriptions.Remove(subscription); });
    }

    /// <inheritdoc />
    public void Unsubscribe<T>(Action<T> handler) where T : IMessage
    {
        lock (_gate)
        {
            var index = _subscriptions.FindIndex(s => s.MessageType == typeof(T) && s.Handler.Equals(handler));
            if (index >= 0) _subscriptions.RemoveAt(index);
        }
    }

    private sealed class Token(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}
