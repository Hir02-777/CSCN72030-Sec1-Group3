namespace NeuroGuard.Core.Messaging;

/// <summary>Base contract for everything that travels on the <see cref="IMessageBus"/>.</summary>
public interface IMessage
{
    /// <summary>When the event happened.</summary>
    DateTime Timestamp { get; }

    /// <summary>Who produced the message (device id, nurse id or component name).</summary>
    string Source { get; }
}
