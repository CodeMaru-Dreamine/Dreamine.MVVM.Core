using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using Dreamine.MVVM.Interfaces.DependencyInjection;

namespace Dreamine.MVVM.Core.DependencyInjection
{
    /// <summary>
    /// Default dependency container implementation for Dreamine.
    /// </summary>
    public sealed class DreamineContainer : IServiceContainer, IDisposable
    {
        private readonly Dictionary<Type, ServiceDescriptor> _descriptors = new Dictionary<Type, ServiceDescriptor>();
        private readonly Dictionary<Type, object> _singletonInstances = new Dictionary<Type, object>();
        // Registration keys can change while an existing consumer still holds a singleton.
        private HashSet<IDisposable>? _ownedSingletons;
        private readonly AsyncLocal<ResolutionContext?> _currentResolutionContext = new AsyncLocal<ResolutionContext?>();
        private readonly IObjectActivator _objectActivator;
        private readonly object _syncRoot = new object();
        private bool _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="DreamineContainer"/> class.
        /// </summary>
        public DreamineContainer()
            : this(new ConstructorActivator(new ConstructorSelector()))
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DreamineContainer"/> class.
        /// </summary>
        /// <param name="objectActivator">The object activator.</param>
        public DreamineContainer(IObjectActivator objectActivator)
        {
            _objectActivator = objectActivator
                ?? throw new ArgumentNullException(nameof(objectActivator));
        }

        /// <summary>
        /// Registers a concrete implementation type as itself.
        /// </summary>
        /// <typeparam name="TImplementation">The concrete implementation type.</typeparam>
        public void Register<TImplementation>()
            where TImplementation : class
        {
            Register<TImplementation, TImplementation>();
        }

        /// <summary>
        /// Registers a service abstraction with a concrete implementation.
        /// </summary>
        /// <typeparam name="TService">The service abstraction type.</typeparam>
        /// <typeparam name="TImplementation">The concrete implementation type.</typeparam>
        public void Register<TService, TImplementation>()
            where TService : class
            where TImplementation : class, TService
        {
            Type serviceType = typeof(TService);
            Type implementationType = typeof(TImplementation);

            lock (_syncRoot)
            {
                ThrowIfDisposed();
                _descriptors[serviceType] = new ServiceDescriptor(
                    serviceType,
                    implementationType,
                    factory: null,
                    instance: null,
                    lifetime: ServiceLifetime.Transient);
                _singletonInstances.Remove(serviceType);
            }
        }

        /// <summary>
        /// Registers a factory for the specified service type.
        /// </summary>
        /// <typeparam name="TService">The service type.</typeparam>
        /// <param name="factory">The factory used to create the service instance.</param>
        public void Register<TService>(Func<TService> factory)
            where TService : class
        {
            if (factory is null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            Type serviceType = typeof(TService);

            lock (_syncRoot)
            {
                ThrowIfDisposed();
                _descriptors[serviceType] = new ServiceDescriptor(
                    serviceType,
                    implementationType: null,
                    factory: () => factory(),
                    instance: null,
                    lifetime: ServiceLifetime.Transient);
                _singletonInstances.Remove(serviceType);
            }
        }

        /// <summary>
        /// Registers a singleton instance for the specified service type.
        /// </summary>
        /// <typeparam name="TService">The service type.</typeparam>
        /// <param name="instance">The singleton instance.</param>
        public void RegisterSingleton<TService>(TService instance)
            where TService : class
        {
            if (instance is null)
            {
                throw new ArgumentNullException(nameof(instance));
            }

            Type serviceType = typeof(TService);

            lock (_syncRoot)
            {
                ThrowIfDisposed();
                _descriptors[serviceType] = new ServiceDescriptor(
                    serviceType,
                    instance.GetType(),
                    factory: null,
                    instance,
                    lifetime: ServiceLifetime.Singleton);

                CacheSingleton(serviceType, instance);
            }
        }

        /// <summary>
        /// Registers a concrete implementation type as itself with singleton lifetime.
        /// </summary>
        /// <typeparam name="TImplementation">The concrete implementation type.</typeparam>
        public void RegisterSingleton<TImplementation>()
            where TImplementation : class
        {
            RegisterSingleton<TImplementation, TImplementation>();
        }

        /// <summary>
        /// Registers a service abstraction with a concrete implementation using singleton lifetime.
        /// </summary>
        /// <typeparam name="TService">The service abstraction type.</typeparam>
        /// <typeparam name="TImplementation">The concrete implementation type.</typeparam>
        public void RegisterSingleton<TService, TImplementation>()
            where TService : class
            where TImplementation : class, TService
        {
            Type serviceType = typeof(TService);
            Type implementationType = typeof(TImplementation);

            lock (_syncRoot)
            {
                ThrowIfDisposed();
                _descriptors[serviceType] = new ServiceDescriptor(
                    serviceType,
                    implementationType,
                    factory: null,
                    instance: null,
                    lifetime: ServiceLifetime.Singleton);
                _singletonInstances.Remove(serviceType);
            }
        }

        /// <summary>
        /// Determines whether the specified service type is registered.
        /// </summary>
        /// <param name="serviceType">The service type.</param>
        /// <returns>True if the service type is registered; otherwise false.</returns>
        public bool IsRegistered(Type serviceType)
        {
            if (serviceType is null)
            {
                throw new ArgumentNullException(nameof(serviceType));
            }

            lock (_syncRoot)
            {
                return _descriptors.ContainsKey(serviceType);
            }
        }

        /// <summary>
        /// Resolves an instance of the specified service type.
        /// </summary>
        /// <typeparam name="TService">The service type.</typeparam>
        /// <returns>The resolved service instance.</returns>
        public TService Resolve<TService>()
            where TService : class
        {
            return (TService)Resolve(typeof(TService));
        }

        /// <summary>
        /// Attempts to resolve an instance of the specified service type without throwing.
        /// </summary>
        /// <typeparam name="TService">The service type.</typeparam>
        /// <param name="result">The resolved instance, or <c>null</c> if not registered.</param>
        /// <returns><c>true</c> if resolved successfully; otherwise <c>false</c>.</returns>
        public bool TryResolve<TService>(out TService? result)
            where TService : class
        {
            try
            {
                result = Resolve<TService>();
                return true;
            }
            catch (InvalidOperationException)
            {
                result = null;
                return false;
            }
        }

        /// <summary>
        /// Resolves an instance of the specified service type.
        /// </summary>
        /// <param name="serviceType">The service type.</param>
        /// <returns>The resolved service instance.</returns>
        public object Resolve(Type serviceType)
        {
            if (serviceType is null)
            {
                throw new ArgumentNullException(nameof(serviceType));
            }

            // AsyncLocal context setup is per-async-flow and must live outside the lock
            // so that nested Resolve calls on the same flow see the same context
            // without requiring lock re-entry ordering to be preserved.
            ResolutionContext? previousContext = _currentResolutionContext.Value;
            bool ownsContext = previousContext is null;
            if (ownsContext)
            {
                _currentResolutionContext.Value = new ResolutionContext();
            }

            try
            {
                lock (_syncRoot)
                {
                    ThrowIfDisposed();
                    return ResolveCore(serviceType);
                }
            }
            finally
            {
                if (ownsContext)
                {
                    _currentResolutionContext.Value = null;
                }
            }
        }

        // Preserve the short ObjectName for normal calls and reentrant shutdown.
        private static ObjectDisposedException ClosedContainerError() =>
            new ObjectDisposedException(nameof(DreamineContainer));

        private void ThrowIfDisposed()
        {
            if (_disposed) throw ClosedContainerError();
        }

        private object ResolveCore(Type serviceType)
        {
            if (_singletonInstances.TryGetValue(serviceType, out object? singleton))
            {
                return singleton;
            }

            if (!_descriptors.TryGetValue(serviceType, out ServiceDescriptor? descriptor))
            {
                if (CanCreateUnregisteredConcreteType(serviceType))
                {
                    return CreateConcrete(serviceType);
                }

                throw new InvalidOperationException(
                    $"Service [{serviceType.FullName}] is not registered.");
            }

            if (!(descriptor.Factory is null))
            {
                return descriptor.Factory();
            }

            if (!(descriptor.Instance is null))
            {
                return descriptor.Instance;
            }

            if (descriptor.ImplementationType is null)
            {
                throw new InvalidOperationException(
                    $"Service [{serviceType.FullName}] has no implementation type.");
            }

            object instance = CreateConcrete(descriptor.ImplementationType);

            if (descriptor.Lifetime == ServiceLifetime.Singleton)
            {
                // Monitor locks allow a constructor to shut down this registry on the same thread.
                if (_disposed)
                {
                    var closed = ClosedContainerError();
                    try { (instance as IDisposable)?.Dispose(); }
                    catch (Exception cleanup) { throw new AggregateException(closed, cleanup); }
                    throw closed;
                }

                CacheSingleton(serviceType, instance);
            }

            return instance;
        }

        private void CacheSingleton(Type serviceType, object instance)
        {
            _singletonInstances[serviceType] = instance;
            if (instance is IDisposable disposable)
            {
                _ownedSingletons ??= new HashSet<IDisposable>(new InstanceIdentity());
                _ownedSingletons.Add(disposable);
            }
        }

        private object CreateConcrete(Type implementationType)
        {
            ResolutionContext context = _currentResolutionContext.Value ?? new ResolutionContext();
            if (!context.TryEnter(implementationType))
            {
                throw new InvalidOperationException(
                    $"Circular dependency detected while resolving [{implementationType.FullName}].");
            }

            try
            {
                return _objectActivator.CreateInstance(implementationType, this);
            }
            finally
            {
                context.Exit(implementationType);
            }
        }

        /// <summary>
        /// Clears registrations and releases each distinct disposable singleton once, including
        /// instances transferred with RegisterSingleton and services replaced before shutdown.
        /// Transient values remain caller-owned.
        /// </summary>
        /// <remarks>All releases are attempted. A single exception preserves its original stack.</remarks>
        /// <exception cref="AggregateException">Several singleton shutdown operations failed.</exception>
        public void Dispose()
        {
            HashSet<IDisposable>? toDispose;

            lock (_syncRoot)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                toDispose = _ownedSingletons;
                _ownedSingletons = null;
                _singletonInstances.Clear();
                _descriptors.Clear();
            }

            // Dispose user code outside the registry lock, after detaching ownership.
            if (toDispose != null) ReleaseSingletons(toDispose);
        }

        private static void ReleaseSingletons(HashSet<IDisposable> owned)
        {
            List<Exception>? errors = null;
            foreach (IDisposable disposable in owned)
            {
                try { disposable.Dispose(); }
                catch (Exception failure) { (errors ??= new List<Exception>()).Add(failure); }
            }

            if (errors == null) return;
            if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
            throw new AggregateException(errors);
        }

        private sealed class InstanceIdentity : IEqualityComparer<IDisposable>
        {
            /// <summary>Compares service identity independently of application value equality.</summary>
            public bool Equals(IDisposable? first, IDisposable? second) => ReferenceEquals(first, second);

            /// <summary>Returns an identity hash that does not call a disposed object's implementation.</summary>
            public int GetHashCode(IDisposable instance) => RuntimeHelpers.GetHashCode(instance);
        }

        private static bool CanCreateUnregisteredConcreteType(Type type)
        {
            return type.IsClass &&
                   !type.IsAbstract &&
                   !type.IsGenericTypeDefinition;
        }
    }
}
