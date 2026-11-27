
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Tests;

[TestClass]
public class MessageBusCoverageTests
{
    private sealed record Ping(int N) : IMessage
    {
        public DateTime Timestamp { get; } = DateTime.UtcNow;
        public string Source => "test";
    }

    private sealed record Pong(int N) : IMessage
    {
        public DateTime Timestamp { get; } = DateTime.UtcNow;
        public string Source => "test";
    }

    [TestMethod]
    public void ThrowingHandler_WithoutFailureSubscriber_OthersStillRun()
    {
        var bus = new MessageBus();
        var received = 0;

        bus.Subscribe<Ping>(_ =>
            throw new InvalidOperationException("Test failure"));

        bus.Subscribe<Ping>(_ => received++);

        bus.Publish(new Ping(1));

        Assert.AreEqual(1, received);
    }

    [TestMethod]
    public void Unsubscribe_UnknownHandler_DoesNotRemoveExistingHandler()
    {
        var bus = new MessageBus();
        var received = 0;

        Action<Ping> registered = _ => received++;
        Action<Ping> unknown = _ => { };

        bus.Subscribe(registered);
        bus.Unsubscribe(unknown);

        bus.Publish(new Ping(1));

        Assert.AreEqual(1, received);
    }

    [TestMethod]
    public void Unsubscribe_MixedMessageTypes_RemovesOnlyMatchingHandler()
    {
        var bus = new MessageBus();

        int pings = 0;
        int pongs = 0;

        Action<Ping> pingHandler = _ => pings++;
        Action<Pong> pongHandler = _ => pongs++;

        bus.Subscribe(pongHandler);
        bus.Subscribe(pingHandler);

        bus.Unsubscribe(pingHandler);

        bus.Publish(new Ping(1));
        bus.Publish(new Pong(1));

        Assert.AreEqual(0, pings);
        Assert.AreEqual(1, pongs);
    }
}
