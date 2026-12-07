// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Plugins;
using Stratos.Core.Tests.Plugins;

namespace Stratos.Core.Tests;

/// <summary>Tests what <c>AddStratosCore</c> registers and with which lifetime.</summary>
public sealed class CoreServiceCollectionExtensionsTests
{
    /// <summary>Verifies the lifetime of each Core service.</summary>
    /// <param name="service">The registered service type.</param>
    /// <param name="lifetime">The lifetime it must have.</param>
    [Theory]
    [InlineData(typeof(TimeProvider), ServiceLifetime.Singleton)]
    [InlineData(typeof(IIdGenerator), ServiceLifetime.Singleton)]
    [InlineData(typeof(IEventPublisher), ServiceLifetime.Scoped)]
    [InlineData(typeof(ExtensionInvokerOptions), ServiceLifetime.Singleton)]
    [InlineData(typeof(SafeExtensionInvoker), ServiceLifetime.Singleton)]
    [InlineData(typeof(IExtensionInvoker), ServiceLifetime.Singleton)]
    [InlineData(typeof(IExtensionQuarantine), ServiceLifetime.Singleton)]
    public void AddStratosCore_Service_HasTheExpectedLifetime(Type service, ServiceLifetime lifetime)
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddStratosCore();

        // Assert
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == service)
            .Which.Lifetime.Should().Be(lifetime);
    }

    /// <summary>Verifies that a clock registered before the call is kept, so IDs follow a test clock.</summary>
    [Fact]
    public void AddStratosCore_ClockAlreadyRegistered_KeepsIt()
    {
        // Arrange
        var clock = new FixedTimeProvider(Samples.Now);
        var services = new ServiceCollection().AddSingleton<TimeProvider>(clock);

        // Act
        using var provider = services.AddStratosCore().BuildServiceProvider();

        // Assert
        provider.GetRequiredService<TimeProvider>().Should().BeSameAs(clock);
        provider.GetRequiredService<IIdGenerator>().NewId().Version.Should().Be(7);
    }

    /// <summary>Verifies that the invoker and the quarantine view are the same object, so they share the circuits.</summary>
    [Fact]
    public void AddStratosCore_Invoker_SharesOneInstanceWithTheQuarantineView()
    {
        // Arrange
        var services = new ServiceCollection().AddSingleton<IExtensionFailureLog, NullExtensionFailureLog>();

        // Act
        using var provider = services.AddStratosCore().BuildServiceProvider();

        // Assert
        var invoker = provider.GetRequiredService<SafeExtensionInvoker>();
        provider.GetRequiredService<IExtensionInvoker>().Should().BeSameAs(invoker);
        provider.GetRequiredService<IExtensionQuarantine>().Should().BeSameAs(invoker);
    }
}
