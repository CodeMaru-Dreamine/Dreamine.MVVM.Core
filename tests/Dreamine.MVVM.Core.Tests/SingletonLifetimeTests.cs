using Dreamine.MVVM.Core.DependencyInjection;
using Xunit;

namespace Dreamine.MVVM.Core.Tests;

/// <summary>Exercises singleton ownership with multiple contracts and failing cleanup.</summary>
[Collection(ContainerCollection.Name)]
public sealed class SingletonLifetimeTests
{
    private interface ISignal { }

    private sealed class Signal(Exception? failure = null) : ISignal, IDisposable
    {
        internal int Stops { get; private set; }

        /// <summary>Releases a signal, optionally reproducing a shutdown error.</summary>
        public void Dispose()
        {
            Stops++;
            if (failure != null) throw failure;
        }

        /// <summary>Models value equality across independent instances.</summary>
        public override bool Equals(object? obj) => obj is Signal;

        /// <summary>Equal values share a hash code.</summary>
        public override int GetHashCode() => typeof(Signal).GetHashCode();
    }

    /// <summary>A single owned object can be accessed through several service keys.</summary>
    [Fact]
    public void SingletonAliasesAreDisposedOnce()
    {
        var container = new DreamineContainer();
        var signal = new Signal();
        container.RegisterSingleton<ISignal>(signal);
        container.RegisterSingleton(signal);
        Assert.Same(container.Resolve<Signal>(), container.Resolve<ISignal>());
        container.Dispose();
        container.Dispose();
        Assert.Equal(1, signal.Stops);
    }

    /// <summary>Cleaning up a failing service must neither lose its exception nor skip another owner.</summary>
    [Fact]
    public void ExitFinishesCleanupAndPreservesTheOnlyFailure()
    {
        var failure = new InvalidOperationException("signal");
        var first = new Signal(failure);
        var other = new Signal();
        var container = new DreamineContainer();
        container.RegisterSingleton<ISignal>(first);
        container.RegisterSingleton(other);
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(container.Dispose));
        Assert.Equal(1, first.Stops);
        Assert.Equal(1, other.Stops);
        container.Dispose();
        Assert.Equal(1, other.Stops);
    }

    /// <summary>Distinct equal values get separate shutdown calls. All errors reach the caller.</summary>
    [Fact]
    public void FailedResetReportsEveryFailureAndPublishesTheFreshRegistry()
    {
        var primary = new InvalidOperationException("first");
        var secondary = new ApplicationException("second");
        DMContainer.Reset();
        try
        {
            DMContainer.RegisterSingleton<ISignal>(new Signal(primary));
            DMContainer.RegisterSingleton(new Signal(secondary));
            var errors = Assert.Throws<AggregateException>(DMContainer.Reset).InnerExceptions;
            Assert.Equal(2, errors.Count);
            Assert.Contains(primary, errors);
            Assert.Contains(secondary, errors);
            Assert.False(DMContainer.IsRegistered<ISignal>());
        }
        finally { DMContainer.Reset(); }
    }

    /// <summary>A closed registry never takes ownership of a newly supplied service.</summary>
    [Fact]
    public void ClosedContainerRejectsEveryRegistrationPath()
    {
        var container = new DreamineContainer();
        using var supplied = new Signal();
        container.Dispose();

        Assert.Throws<ObjectDisposedException>(() => container.RegisterSingleton<ISignal>(supplied));
        Assert.Throws<ObjectDisposedException>(() => container.RegisterSingleton<ISignal, Signal>());
        Assert.Throws<ObjectDisposedException>(() => container.Register<ISignal, Signal>());
        Assert.Throws<ObjectDisposedException>(() => container.Register<ISignal>(() => supplied));
        Assert.False(container.IsRegistered(typeof(ISignal)));
        container.Dispose();
        Assert.Equal(0, supplied.Stops);
    }

    /// <summary>A cached resolver must not silently create fresh objects after shutdown.</summary>
    [Fact]
    public void ClosedContainerStopsImplicitActivation()
    {
        var container = new DreamineContainer();
        container.Dispose();
        var error = Assert.Throws<ObjectDisposedException>(() => container.Resolve<object>());
        Assert.Equal(nameof(DreamineContainer), error.ObjectName);
        Assert.False(container.TryResolve<object>(out var result));
        Assert.Null(result);
    }

    private sealed class StopDuringCreation : IDisposable
    {
        private readonly Signal signal;

        /// <summary>Models an application shutdown that occurs inside a singleton constructor.</summary>
        public StopDuringCreation(DreamineContainer container, Func<ISignal> probe)
        {
            signal = (Signal)probe();
            container.Dispose();
        }

        /// <summary>Records the release of this newly constructed object.</summary>
        public void Dispose() => signal.Dispose();
    }

    /// <summary>A reentrant shutdown cannot repopulate the singleton cache during construction.</summary>
    [Fact]
    public void ShutdownDuringActivationRetiresTheNewSingleton()
    {
        var container = new DreamineContainer();
        var signal = new Signal();
        container.RegisterSingleton(container);
        container.RegisterSingleton<Func<ISignal>>(() => signal);
        container.RegisterSingleton<StopDuringCreation>();
        Assert.Throws<ObjectDisposedException>(() => container.Resolve<StopDuringCreation>());
        container.Dispose();
        Assert.Equal(1, signal.Stops);
        Assert.False(container.TryResolve<StopDuringCreation>(out _));
    }

    /// <summary>Shutdown and cleanup exceptions remain observable when creation completes too late.</summary>
    [Fact]
    public void FailedReentrantCleanupPreservesBothCauses()
    {
        var failure = new ApplicationException("late failure");
        var signal = new Signal(failure);
        using var container = new DreamineContainer();
        container.RegisterSingleton(container);
        container.RegisterSingleton<Func<ISignal>>(() => signal);
        container.RegisterSingleton<StopDuringCreation>();
        var causes = Assert.Throws<AggregateException>(
            () => container.Resolve<StopDuringCreation>()).InnerExceptions;
        Assert.Collection(causes, error => Assert.IsType<ObjectDisposedException>(error),
            error => Assert.Same(failure, error));
        Assert.Equal(1, signal.Stops);
    }

    /// <summary>The consumer owns transient results. Disposing their container only ends its singleton.</summary>
    [Fact]
    public void TransientResultsRemainTheConsumersResponsibility()
    {
        var container = new DreamineContainer();
        var signal = new Signal();
        container.RegisterSingleton<ISignal>(signal);
        container.Register(() => new Signal());
        Assert.True(container.TryResolve<Signal>(out var instance));
        using var first = instance!;
        using var second = container.Resolve<Signal>();
        Assert.NotSame(first, second);
        container.Dispose();
        Assert.Equal(1, signal.Stops);
        Assert.Equal(0, first.Stops);
        Assert.Equal(0, second.Stops);
    }
}
