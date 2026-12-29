using Dreamine.MVVM.Core.DependencyInjection;
using Xunit;

namespace Dreamine.MVVM.Core.Tests;

/// <summary>Checks that replacing a registration does not lose ownership of a live service.</summary>
[Collection(ContainerCollection.Name)]
public sealed class ReplacementLifetimeTests
{
    private interface IListener { }

    private sealed class Publisher
    {
        internal event Action? Tick;
        internal void Send() => Tick?.Invoke();
    }

    private sealed class Listener : IListener, IDisposable
    {
        private readonly Publisher _publisher;

        /// <summary>Attaches to a publisher whose lifetime is independent of the container.</summary>
        public Listener(Publisher publisher)
        {
            _publisher = publisher;
            _publisher.Tick += Receive;
        }

        internal int Calls { get; private set; }
        internal int Disposals { get; private set; }
        private void Receive() => Calls++;

        /// <summary>Releases the external subscription and records every disposal attempt.</summary>
        public void Dispose()
        {
            Disposals++;
            _publisher.Tick -= Receive;
        }
    }

    /// <summary>All supported replacement paths must account for the previous owned listener.</summary>
    /// <param name="replacement">The registration path that supersedes the first instance.</param>
    [Theory]
    [InlineData("instance")]
    [InlineData("singleton type")]
    [InlineData("transient type")]
    [InlineData("factory")]
    public void ReplacingSingletonPreservesShutdownOwnership(string replacement)
    {
        var publisher = new Publisher();
        var container = new DreamineContainer();
        container.RegisterSingleton(publisher);
        container.RegisterSingleton<IListener, Listener>();
        var previous = Assert.IsType<Listener>(container.Resolve<IListener>());
        publisher.Send();
        Assert.Equal(1, previous.Calls);

        switch (replacement)
        {
            case "instance": container.RegisterSingleton<IListener>(new Listener(publisher)); break;
            case "singleton type": container.RegisterSingleton<IListener, Listener>(); break;
            case "transient type": container.Register<IListener, Listener>(); break;
            case "factory": container.Register<IListener>(() => new Listener(publisher)); break;
            default: throw new ArgumentOutOfRangeException(nameof(replacement), replacement, "Unknown registration mode.");
        }

        var current = Assert.IsType<Listener>(container.Resolve<IListener>());
        Assert.NotSame(previous, current);
        Assert.Equal(0, previous.Disposals);
        container.Dispose();
        container.Dispose();
        publisher.Send();
        Assert.Equal(1, previous.Calls);
        Assert.Equal(1, previous.Disposals);
        bool transient = replacement is "transient type" or "factory";
        Assert.Equal(transient ? 0 : 1, current.Disposals);
        Assert.Equal(transient ? 1 : 0, current.Calls);
        if (transient) current.Dispose();
    }

    /// <summary>A supplied singleton can hold several keys and leave every lookup before shutdown.</summary>
    [Fact]
    public void ReplacedAliasesReleaseOnlyOneListenerAtShutdown()
    {
        var publisher = new Publisher();
        var container = new DreamineContainer();
        var first = new Listener(publisher);
        var next = new Listener(publisher);
        container.RegisterSingleton(first);
        container.RegisterSingleton<IListener>(first);
        container.RegisterSingleton(next);
        Assert.Same(first, container.Resolve<IListener>());
        container.RegisterSingleton<IListener>(next);
        container.RegisterSingleton(next);
        Assert.Equal(0, first.Disposals);
        container.Dispose();
        publisher.Send();
        Assert.Equal(1, first.Disposals);
        Assert.Equal(1, next.Disposals);
        Assert.Equal(0, first.Calls + next.Calls);
    }
}
