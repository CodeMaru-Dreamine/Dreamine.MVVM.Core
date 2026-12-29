<!--!
\file README.md
\brief Dreamine.MVVM.Core - Runtime implementation for dependency injection and auto-registration.
\details Provides the default Dreamine service container, object activation, service lifetime handling, and convention-based auto-registration infrastructure.
\author Dreamine Core Team
\date 2026-04-29
\version 1.1.0
-->

# Dreamine.MVVM.Core

[![CI](https://github.com/CodeMaru-Dreamine/Dreamine.MVVM.Core/actions/workflows/ci.yml/badge.svg)](https://github.com/CodeMaru-Dreamine/Dreamine.MVVM.Core/actions/workflows/ci.yml) [![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=CodeMaru-Dreamine_Dreamine.MVVM.Core&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=CodeMaru-Dreamine_Dreamine.MVVM.Core) [![Security](https://sonarcloud.io/api/project_badges/measure?project=CodeMaru-Dreamine_Dreamine.MVVM.Core&metric=security_rating)](https://sonarcloud.io/summary/new_code?id=CodeMaru-Dreamine_Dreamine.MVVM.Core) [![Coverage](https://sonarcloud.io/api/project_badges/measure?project=CodeMaru-Dreamine_Dreamine.MVVM.Core&metric=coverage)](https://sonarcloud.io/summary/new_code?id=CodeMaru-Dreamine_Dreamine.MVVM.Core)<br>
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE) [![.NET](https://img.shields.io/badge/.NET-8-512BD4)](https://dotnet.microsoft.com/) [![Visual Studio](https://img.shields.io/badge/Visual%20Studio-2022%20%7C%202026-5C2D91)](https://visualstudio.microsoft.com/)<br>
[![NuGet](https://img.shields.io/nuget/v/Dreamine.MVVM.Core.svg?label=nuget)](https://www.nuget.org/packages/Dreamine.MVVM.Core/) [![Downloads](https://img.shields.io/nuget/dt/Dreamine.MVVM.Core.svg?label=downloads)](https://www.nuget.org/packages/Dreamine.MVVM.Core/) [![Docs](https://img.shields.io/badge/Docs-dreamine.kr-2496ED)](https://dreamine.kr/libraries?lang=en) [![Guide](https://img.shields.io/badge/Guide-dreamine.kr-2496ED)](https://dreamine.kr/guide?lang=en) [![Playground](https://img.shields.io/badge/Playground-dreamine.kr-6F42C1)](https://dreamine.kr/playground?lang=en) [![Book](https://img.shields.io/badge/Book-MVVM%20Architecture-black)](https://bookk.co.kr/bookStore/69c0f1b41461ec1ae849a0f6)
![.NET Standard 2.1](https://img.shields.io/badge/.NET%20Standard-2.1-512BD4.svg)

**Dreamine.MVVM.Core** is the lightweight runtime infrastructure module of the Dreamine MVVM framework.

It provides the default dependency injection implementation used by Dreamine modules, including explicit service registration, constructor-based resolution, singleton instance handling, object activation, and convention-based auto-registration.

This package is intentionally focused on runtime infrastructure. It must remain independent from WPF-specific UI concepts such as `Window`, `UserControl`, `FrameworkElement`, `ContentControl`, and `DataContext`.

[➡️ 한국어 문서 보기](./README_KO.md)

---

## Install 1.1.0 and try it

This branch targets net8.0 + netstandard2.1. Build the .NET Standard target with C# 8. SDK 9 and 10 applications consume the compatible .NET 8 asset.

Check that your configured source contains the version below. Before publication, use a local feed containing the build. The NuGet badge links to the published versions.

```sh
dotnet add package Dreamine.MVVM.Core --version 1.1.0
```

### Example

```csharp
using Dreamine.MVVM.Core.DependencyInjection;

internal static class Startup
{
    internal static bool Check()
    {
        using var services = new DreamineContainer();
        var state = new object();
        services.RegisterSingleton(state);
        return ReferenceEquals(state, services.Resolve<object>());
    }
}
```

```mermaid
flowchart LR
    App --> Core --> Locators --> Interfaces
    Core --> Attributes
```

### Upgrade and release notes

Shutdown releases each owned disposable singleton once by reference, including explicitly registered instances. Closing a registry stops new registrations and resolutions. The caller owns transient results. Use `DMContainer.Reset()` to install a fresh default and then dispose the previous container if it implements IDisposable. `SetContainer` only changes the active reference. The host owns the lifetime of the displaced container.

Replacing a registration changes future lookups. Existing consumers can keep using the previous instance. The container keeps each owned disposable singleton until shutdown, even after its last key is replaced. For services replaced on every screen, use a short-lived container or a caller-owned transient and end its lifetime with the screen.

No public member was removed. Check the following when migrating.

### Troubleshooting

Use a fresh container after shutdown. Multiple cleanup errors are reported as an AggregateException. Do not register a borrowed disposable as an owned singleton. Locators 1.1.0 or later is required.

## What this library provides

Dreamine.MVVM.Core provides:

- `DMContainer` static facade
- `DreamineContainer` default dependency container implementation
- thread-safe registration, resolution, and singleton creation
- transient service registration
- singleton service registration
- factory-based service registration
- constructor-based dependency resolution
- singleton instance caching
- circular dependency detection
- convention-based auto-registration
- assembly type scanning
- object activation through `IObjectActivator`
- static facade reset and container replacement APIs for test isolation

---

## Package Role

`Dreamine.MVVM.Core` implements infrastructure contracts defined by `Dreamine.MVVM.Interfaces`.

Recommended dependency direction:

```text
Dreamine.MVVM.Interfaces
        ↑
Dreamine.MVVM.Core
        ↑
Dreamine.MVVM.Wpf / Dreamine.MVVM.Locators / Application modules
```

`Dreamine.MVVM.Core` should not contain WPF-specific binding or navigation logic. WPF-specific behavior belongs in WPF-focused packages.

---

## Service Lifetime Policy

Dreamine.MVVM.Core uses explicit lifetime behavior.

| Registration API | Lifetime | Notes |
|---|---:|---|
| `Register<TImplementation>()` | Transient | Creates a new instance when resolved. |
| `Register<TService, TImplementation>()` | Transient | Uses abstraction-to-implementation mapping. |
| `Register<TService>(Func<TService>)` | Transient | Executes the factory whenever resolved. |
| `RegisterSingleton<TService>(TService)` | Singleton | Stores the provided instance. |
| `RegisterSingleton<TImplementation>()` | Singleton | Creates and caches one instance on first resolve. |
| `RegisterSingleton<TService, TImplementation>()` | Singleton | Abstraction-to-implementation singleton mapping. |
| `AutoRegisterAll(Assembly)` | Singleton for matched types | Preserves Dreamine auto-registration behavior. |
| `DMContainer.Reset()` | Static facade reset | Installs a new default and then disposes the previous container when supported. |
| `DMContainer.SetContainer(IServiceContainer)` | Static facade replacement | Changes the active container. Keep the previous one for restoration or release it when all users have finished. |

> Important: auto-registered types are registered as singleton services by default. This keeps automatically discovered ViewModels, Models, Events, and Managers stable across repeated resolution unless the application explicitly registers another lifetime.

`DreamineContainer` serializes registration and resolution internally. Singleton lazy creation is guarded so concurrent first resolves produce one shared instance. Circular dependency detection is stored in a per-resolution context instead of shared container state.

---

## Auto-Registration

`DMContainer.AutoRegisterAll(rootAssembly)` scans candidate assemblies and registers supported concrete types.

Auto-registration is implemented through:

- `AutoRegistrationService`
- `AssemblyTypeScanner`
- `NamingConventionAutoRegistrationFilter`

The current naming convention targets concrete non-generic classes whose names or full names match supported Dreamine conventions, including:

- `*Model`
- `*Event`
- `*ViewModel`
- `*Manager` only when the type is under a `.Managers.` or `.xaml.` namespace
- `.xaml.Model`
- `.xaml.Event`
- `.xaml.ViewModel`
- types marked with an attribute named `DreamineRegisterAttribute` or `DreamineAutoRegisterAttribute`

Matched types are registered using singleton lifetime.

---

## Project Structure

```text
Dreamine.MVVM.Core
├── DMContainer.cs
├── AutoRegistration
│   ├── AssemblyTypeScanner.cs
│   ├── AutoRegistrationService.cs
│   └── NamingConventionAutoRegistrationFilter.cs
└── DependencyInjection
    ├── ConstructorActivator.cs
    ├── ConstructorSelector.cs
    ├── DreamineContainer.cs
    ├── ResolutionContext.cs
    ├── ServiceDescriptor.cs
    └── ServiceLifetime.cs
```

---

## Requirements

- `net8.0` · `netstandard2.1`

---

## Installation

### Project Reference

```xml
<ItemGroup>
  <ProjectReference Include="..\Dreamine.MVVM.Interfaces\Dreamine.MVVM.Interfaces.csproj" />
  <ProjectReference Include="..\Dreamine.MVVM.Core\Dreamine.MVVM.Core.csproj" />
</ItemGroup>
```

### NuGet

```bash
dotnet add package Dreamine.MVVM.Core
```

---

## Quick Start

### Register a transient service

```csharp
DMContainer.Register<IMyService, MyService>();
```

### Register a factory

```csharp
DMContainer.Register<IMyService>(() => new MyService());
```

### Register a singleton instance

```csharp
var service = new MyService();
DMContainer.RegisterSingleton<IMyService>(service);
```

### Register a singleton type

```csharp
DMContainer.RegisterSingleton<IMyService, MyService>();
```

### Resolve a service

```csharp
IMyService service = DMContainer.Resolve<IMyService>();
```

### Auto-register Dreamine application types

```csharp
DMContainer.AutoRegisterAll(typeof(App).Assembly);
```

### Reset the static facade in tests

```csharp
DMContainer.Reset();
```

### Replace the static facade container

Only swap the process-wide facade while your host has exclusive access. The example restores the previous container even if resolution fails. The local container is disposed after the restoration. Prefer a local instance without a global swap for concurrent tests.

```csharp
using Dreamine.MVVM.Core;
using Dreamine.MVVM.Core.DependencyInjection;
using Dreamine.MVVM.Interfaces.DependencyInjection;

internal static class IsolatedHost
{
    internal static bool Check()
    {
        var previous = (IServiceContainer)DMContainer.GetResolver();
        using var local = new DreamineContainer();
        DMContainer.SetContainer(local);
        try
        {
            var state = new object();
            DMContainer.RegisterSingleton(state);
            return ReferenceEquals(state, DMContainer.Resolve<object>());
        }
        finally
        {
            DMContainer.SetContainer(previous);
        }
    }
}
```

---

## Component Reference

### DMContainer

`DMContainer` is a static facade over the default `DreamineContainer` instance.

Its role is to preserve simple application-level usage while delegating actual behavior to focused infrastructure components.

`DMContainer` should remain thin. It should not directly contain assembly scanning, constructor selection, object activation, or lifetime-management logic.

---

### DreamineContainer

`DreamineContainer` is the default dependency container implementation.

Responsibilities:

- store service descriptors
- resolve registered services
- resolve constructor dependencies
- cache singleton instances
- create transient instances
- detect circular dependencies during resolution
- delegate object creation to `IObjectActivator`

---

### ConstructorActivator

`ConstructorActivator` creates object instances using constructor injection.

Responsibilities:

- select a constructor through `IConstructorSelector`
- resolve constructor parameters through `IServiceResolver`
- create an object instance through reflection

---

### AutoRegistrationService

`AutoRegistrationService` performs convention-based service registration.

Responsibilities:

- scan candidate assemblies
- filter supported concrete types
- register matched types as singleton services

---

## Design Goals

Dreamine.MVVM.Core prioritizes:

- explicit behavior over hidden runtime magic
- low dependency surface
- constructor-based composition
- interface-driven infrastructure
- predictable service lifetime behavior
- compatibility with Dreamine auto-registration
- separation between contracts and implementations
- independence from WPF-specific UI concerns

---

## Related Modules

Typical composition with other Dreamine packages:

- `Dreamine.MVVM.Interfaces`
- `Dreamine.MVVM.Attributes`
- `Dreamine.MVVM.Generators`
- `Dreamine.MVVM.Locators`
- `Dreamine.MVVM.Locators.Wpf`
- `Dreamine.MVVM.ViewModels`
- `Dreamine.MVVM.Wpf`

---

## License

MIT License
