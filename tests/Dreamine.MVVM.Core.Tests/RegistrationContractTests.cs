using System.Reflection;
using Dreamine.MVVM.Core.AutoRegistration;
using Dreamine.MVVM.Core.DependencyInjection;
using Xunit;

namespace Dreamine.MVVM.Core.Tests;

/// <summary>Exercises registration and activation through the production public entry points.</summary>
[Collection(ContainerCollection.Name)]
public sealed class RegistrationContractTests
{
    /// <summary>Previously registered singleton objects keep their identity across an assembly scan.</summary>
    [Fact]
    public void DiscoveriesRespectAnExplicitRegistrationAndTheSelectedRegistry()
    {
        using var isolated = new DreamineContainer();
        var seed = new AutoRegistrationTests.CustomerModel();
        isolated.RegisterSingleton(seed);
        var root = typeof(AutoRegistrationTests.CustomerModel).Assembly;
        DMContainer.Reset();
        try
        {
            DreamineAutoRegistrar.RegisterAll(root, isolated);
            Assert.Same(seed, isolated.Resolve<AutoRegistrationTests.CustomerModel>());
            Assert.True(isolated.IsRegistered(typeof(AutoRegistrationTests.CustomerEvent)));
            Assert.False(DMContainer.IsRegistered<AutoRegistrationTests.CustomerEvent>());
            // The deprecated facade must remain a public static entry point for existing binaries.
            var legacy = typeof(DMContainer).GetMethod(nameof(DMContainer.AutoRegisterAll), new[] { typeof(Assembly) });
            Assert.NotNull(legacy);
            Assert.True(legacy.IsStatic);
            Assert.NotNull(legacy.GetCustomAttribute<ObsoleteAttribute>());
            legacy.CreateDelegate<Action<Assembly>>()(root);
            Assert.True(DMContainer.IsRegistered<AutoRegistrationTests.CustomerEvent>());
            DreamineAutoRegistrar.RegisterAll(root);
            Assert.True(DMContainer.IsRegistered<AutoRegistrationTests.CustomerEvent>());
            Assert.NotSame(seed, DMContainer.Resolve<AutoRegistrationTests.CustomerModel>());
        }
        finally { DMContainer.Reset(); }
    }

    /// <summary>Checks service boundaries before any application registration can be changed.</summary>
    [Fact]
    public void InvalidRegistrationAndResolutionLeaveExistingStateIntact()
    {
        using var container = new DreamineContainer();
        var value = new AutoRegistrationTests.CustomerModel();
        container.RegisterSingleton(value);
        Assert.Throws<ArgumentNullException>("factory", () => container.Register<AutoRegistrationTests.CustomerModel>(null!));
        Assert.Throws<ArgumentNullException>("instance", () => container.RegisterSingleton<AutoRegistrationTests.CustomerModel>(null!));
        Assert.Throws<ArgumentNullException>("serviceType", () => container.Resolve(null!));
        Assert.Throws<ArgumentNullException>("serviceType", () => container.IsRegistered(null!));
        Assert.Same(value, container.Resolve<AutoRegistrationTests.CustomerModel>());
    }

    /// <summary>Verifies activation from a selected constructor and the caller's actual resolver.</summary>
    [Fact]
    public void ConstructorActivatorUsesTheGivenResolver()
    {
        var selector = new ConstructorSelector();
        using var container = new DreamineContainer();
        var dependency = new AutoRegistrationTests.CustomerModel();
        container.RegisterSingleton(dependency);
        var activator = new ConstructorActivator(selector);
        var instance = Assert.IsType<Detail>(activator.CreateInstance(typeof(Detail), container));
        Assert.Same(dependency, instance.Model);
        Assert.Throws<ArgumentNullException>("constructorSelector", () => new ConstructorActivator(null!));
        Assert.Throws<ArgumentNullException>("implementationType", () => activator.CreateInstance(null!, container));
        Assert.Throws<ArgumentNullException>("resolver", () => activator.CreateInstance(typeof(Detail), null!));
        Assert.Throws<ArgumentNullException>("objectActivator", () => new DreamineContainer(null!));
    }

    /// <summary>Checks discovery argument validation without scanning unrelated assemblies for an invalid request.</summary>
    [Fact]
    public void InvalidAssemblyDiscoveryReportsTheFailingInput()
    {
        var scanner = new AssemblyTypeScanner();
        var filter = new NamingConventionAutoRegistrationFilter();
        var registrar = new AutoRegistrationService(scanner, filter);
        using var container = new DreamineContainer();
        Assert.Throws<ArgumentNullException>("rootAssembly", () => scanner.GetCandidateAssemblies(null!));
        Assert.Throws<ArgumentNullException>("assembly", () => scanner.GetLoadableTypes(null!));
        Assert.Throws<ArgumentNullException>("type", () => filter.IsTarget(null!));
        Assert.Throws<ArgumentNullException>("rootAssembly", () => registrar.RegisterAll(null!, container));
        Assert.Throws<ArgumentNullException>("registry", () => registrar.RegisterAll(typeof(Detail).Assembly, null!));
        Assert.Throws<ArgumentNullException>("filter", () => new AutoRegistrationService(scanner, null!));
        Assert.Throws<ArgumentNullException>("typeScanner", () => new AutoRegistrationService(null!, filter));
    }

    private sealed class Detail
    {
        /// <summary>Creates an object with a constructor-only dependency.</summary>
        public Detail(AutoRegistrationTests.CustomerModel model) => Model = model;
        internal AutoRegistrationTests.CustomerModel Model { get; }
    }
}
