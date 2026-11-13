namespace NeuroGuard.Core.Messaging;

/// <summary>
/// In-process publish/subscribe bus shared by every component.
/// A subscriber to a base type or interface (e.g. <see cref="IMessage"/>) receives every message assignable to it.
/// </summary>
public interface IMessageBus
{
    /// <summary>Raised when a handler throws; the remaining handlers still run.</summary>
    event Action<Exception, IMessage>? HandlerFailed;

    /// <summary>Delivers <paramref name="message"/> to every matching subscriber.</summary>
    void Publish<T>(T message) where T : IMessage;

    /// <summary>Registers <paramref name="handler"/>; dispose the result to unsubscribe.</summary>
    IDisposable Subscribe<T>(Action<T> handler) where T : IMessage;

    /// <summary>Removes a handler previously registered with <see cref="Subscribe{T}"/>.</summary>
    void Unsubscribe<T>(Action<T> handler) where T : IMessage;
}
