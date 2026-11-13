using System.Collections.Concurrent;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Tests;

[TestClass]
public class MessageBusTests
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

    private readonly MessageBus _bus = new();

    [TestMethod]
    public void Publish_WithNoSubscribers_DoesNothing() => _bus.Publish(new Ping(1));

    [TestMethod]
    public void Publish_WithOneSubscriber_DeliversMessage()
    {
        Ping? got = null;
        _bus.Subscribe<Ping>(p => got = p);
        _bus.Publish(new Ping(7));
        Assert.AreEqual(7, got?.N);
    }

    [TestMethod]
    public void Publish_WithManySubscribers_DeliversToAll()
    {
        var count = 0;
        for (var i = 0; i < 5; i++) _bus.Subscribe<Ping>(_ => count++);
        _bus.Publish(new Ping(1));
        Assert.AreEqual(5, count);
    }

    [TestMethod]
    public void Unsubscribe_StopsDelivery()
    {
        var count = 0;
        Action<Ping> handler = _ => count++;
        _bus.Subscribe(handler);
        _bus.Unsubscribe(handler);
        _bus.Publish(new Ping(1));
        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void DisposingSubscription_StopsDelivery_AndIsIdempotent()
    {
        var count = 0;
        var sub = _bus.Subscribe<Ping>(_ => count++);
        sub.Dispose();
        sub.Dispose();
        _bus.Publish(new Ping(1));
        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public void IMessageSubscriber_ReceivesAllMessageTypes()
    {
        var got = new List<IMessage>();
        _bus.Subscribe<IMessage>(got.Add);
        _bus.Publish(new Ping(1));
        _bus.Publish(new Pong(2));
        Assert.AreEqual(2, got.Count);
        Assert.IsInstanceOfType(got[0], typeof(Ping));
        Assert.IsInstanceOfType(got[1], typeof(Pong));
    }

    [TestMethod]
    public void Publish_AsInterface_StillReachesConcreteSubscribers()
    {
        var count = 0;
        _bus.Subscribe<Ping>(_ => count++);
        _bus.Publish<IMessage>(new Ping(1));
        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void TwoMessageTypes_StaySeparate()
    {
        int pings = 0, pongs = 0;
        _bus.Subscribe<Ping>(_ => pings++);
        _bus.Subscribe<Pong>(_ => pongs++);
        _bus.Publish(new Ping(1));
        _bus.Publish(new Ping(2));
        _bus.Publish(new Pong(3));
        Assert.AreEqual(2, pings);
        Assert.AreEqual(1, pongs);
    }

    [TestMethod]
    public void ThrowingHandler_IsReported_AndOthersStillRun()
    {
        var after = 0;
        (Exception Ex, IMessage Msg)? failure = null;
        _bus.HandlerFailed += (ex, msg) => failure = (ex, msg);
        _bus.Subscribe<Ping>(_ => throw new InvalidOperationException("boom"));
        _bus.Subscribe<Ping>(_ => after++);

        var ping = new Ping(1);
        _bus.Publish(ping);

        Assert.AreEqual(1, after);
        Assert.IsInstanceOfType(failure?.Ex, typeof(InvalidOperationException));
        Assert.AreSame(ping, failure?.Msg);
    }

    [TestMethod]
    public void HandlerMaySubscribeDuringPublish_WithoutDeadlock()
    {
        _bus.Subscribe<Ping>(_ => _bus.Subscribe<Pong>(_ => { }));
        _bus.Publish(new Ping(1));
    }

    [TestMethod]
    public void ConcurrentPublishes_FromManyThreads_AreAllDelivered()
    {
        var received = new ConcurrentBag<int>();
        _bus.Subscribe<Ping>(p => received.Add(p.N));

        Parallel.For(0, 1000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            _bus.Publish(new Ping(i));
            if (i % 10 == 0) _bus.Subscribe<Pong>(_ => { }).Dispose(); // churn the subscriber list meanwhile
        });

        Assert.AreEqual(1000, received.Count);
        CollectionAssert.AreEquivalent(Enumerable.Range(0, 1000).ToList(), received.ToList());
    }
}
