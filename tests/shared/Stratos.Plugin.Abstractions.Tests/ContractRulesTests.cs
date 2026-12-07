// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;

namespace Stratos.Plugin.Abstractions.Tests;

/// <summary>
/// Rules the whole contract assembly must keep. They run over every type, so a contract added later is
/// checked without a new test.
/// </summary>
public sealed class ContractRulesTests
{
    private static readonly Assembly _contract = typeof(IStratosPlugin).Assembly;

    /// <summary>
    /// Verifies that the contract depends only on the SDK, the runtime, and the two registration abstractions:
    /// no server internals and no GPL code reach a plugin author through it (licensing rules).
    /// </summary>
    [Fact]
    public void References_Contract_OnlySdkRuntimeAndRegistrationAbstractions()
    {
        // Arrange
        string[] allowed =
        [
            "Stratos.Sdk",
            "Microsoft.Extensions.Configuration.Abstractions",
            "Microsoft.Extensions.DependencyInjection.Abstractions",
        ];

        // Act
        var others = _contract.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !allowed.Contains(name) && !name.StartsWith("System.", StringComparison.Ordinal) && name != "netstandard")
            .ToArray();

        // Assert
        others.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that every asynchronous contract method takes a <see cref="CancellationToken"/> as its last
    /// parameter (code-style.md): the server must be able to stop a plugin call that takes too long.
    /// </summary>
    [Fact]
    public void AsyncMethods_AllInterfaces_EndWithACancellationToken()
    {
        // Act
        var violations = _contract.GetExportedTypes()
            .Where(type => type.IsInterface)
            .SelectMany(type => type.GetMethods())
            .Where(method => typeof(Task).IsAssignableFrom(method.ReturnType)
                || method.ReturnType == typeof(ValueTask)
                || (method.ReturnType.IsGenericType && method.ReturnType.GetGenericTypeDefinition() == typeof(ValueTask<>)))
            .Where(method => method.GetParameters().LastOrDefault()?.ParameterType != typeof(CancellationToken)
                || !method.Name.EndsWith("Async", StringComparison.Ordinal))
            .Select(method => $"{method.DeclaringType!.Name}.{method.Name}")
            .ToArray();

        // Assert
        violations.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that every extension point shipped in this package is an interface, so a plugin implements
    /// it and nothing forces a base class on it.
    /// </summary>
    [Fact]
    public void ExtensionPoints_All_AreInterfaces()
    {
        // Act
        var extensionPoints = _contract.GetExportedTypes()
            .Where(type => type != typeof(Stratos.Plugin.Abstractions.Extensions.IExtension)
                && typeof(Stratos.Plugin.Abstractions.Extensions.IExtension).IsAssignableFrom(type))
            .ToArray();

        // Assert
        extensionPoints.Should().NotBeEmpty().And.OnlyContain(type => type.IsInterface);
    }
}
