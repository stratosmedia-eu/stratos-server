// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;

namespace Stratos.Core.Tests;

/// <summary>
/// Skeleton check from FND-02: proves the test stack runs and the project under test is referenced.
/// Replace it with real tests when <c>Stratos.Core</c> gets its first code.
/// </summary>
public sealed class ProjectWiringTests
{
    /// <summary>
    /// Verifies that the <c>Stratos.Core</c> assembly is copied next to the tests and can be loaded.
    /// </summary>
    [Fact]
    public void Load_ProjectUnderTest_ReturnsItsAssembly()
    {
        // Arrange
        var assemblyName = new AssemblyName("Stratos.Core");

        // Act
        var assembly = Assembly.Load(assemblyName);

        // Assert
        assembly.GetName().Name.Should().Be("Stratos.Core");
    }
}
