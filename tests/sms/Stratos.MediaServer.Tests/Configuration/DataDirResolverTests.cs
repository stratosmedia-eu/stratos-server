// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Tests.Configuration;

/// <summary>Tests the order in which <see cref="DataDirResolver"/> looks for the data directory.</summary>
public sealed class DataDirResolverTests
{
    private static readonly string _root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "stratos-resolver"));
    private static readonly string _appData = Path.Combine(_root, "appdata");
    private static readonly string _binaries = Path.Combine(_root, "bin");

    /// <summary>Verifies that <c>STRATOS_DATA_DIR</c> wins over the configured value and the container default.</summary>
    [Fact]
    public void Resolve_EnvironmentVariableSet_UsesIt()
    {
        // Arrange
        var fromEnvironment = Path.Combine(_root, "from-env");
        var environment = Environment(dataDir: fromEnvironment, inContainer: true);

        // Act
        var resolved = DataDirResolver.Resolve(Path.Combine(_root, "configured"), environment, _appData, _binaries);

        // Assert
        resolved.Should().Be(fromEnvironment);
    }

    /// <summary>Verifies that the configured value is used when the environment variable is missing or blank.</summary>
    /// <param name="environmentValue">The value of <c>STRATOS_DATA_DIR</c>.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Resolve_OnlyConfigured_UsesTheConfiguredValue(string? environmentValue)
    {
        // Arrange
        var configured = Path.Combine(_root, "configured");
        var environment = Environment(dataDir: environmentValue, inContainer: true);

        // Act
        var resolved = DataDirResolver.Resolve(configured, environment, _appData, _binaries);

        // Assert
        resolved.Should().Be(configured);
    }

    /// <summary>Verifies that a relative path becomes an absolute one.</summary>
    [Fact]
    public void Resolve_RelativePath_ReturnsAbsolutePath()
    {
        // Arrange
        var environment = Environment(dataDir: null, inContainer: false);

        // Act
        var resolved = DataDirResolver.Resolve("stratos-data", environment, _appData, _binaries);

        // Assert
        resolved.Should().Be(Path.GetFullPath("stratos-data"));
    }

    /// <summary>Verifies that a container without any setting uses <c>/config</c>.</summary>
    /// <param name="containerValue">The value of <c>DOTNET_RUNNING_IN_CONTAINER</c>.</param>
    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    public void Resolve_InContainer_UsesConfigMount(string containerValue)
    {
        // Arrange
        string? Environment(string name) => name == "DOTNET_RUNNING_IN_CONTAINER" ? containerValue : null;

        // Act
        var resolved = DataDirResolver.Resolve(configured: null, Environment, _appData, _binaries);

        // Assert
        resolved.Should().Be("/config");
    }

    /// <summary>Verifies that outside a container the data directory is a Stratos folder in the user's application data.</summary>
    [Fact]
    public void Resolve_NothingSet_UsesApplicationData()
    {
        // Arrange
        var environment = Environment(dataDir: null, inContainer: false);

        // Act
        var resolved = DataDirResolver.Resolve(configured: "", environment, _appData, _binaries);

        // Assert
        resolved.Should().Be(Path.Combine(_appData, "Stratos"));
    }

    /// <summary>Verifies that an account without an application-data folder gets a folder next to the binaries.</summary>
    [Fact]
    public void Resolve_NoApplicationDataFolder_FallsBackToTheBinariesFolder()
    {
        // Arrange
        var environment = Environment(dataDir: null, inContainer: false);

        // Act
        var resolved = DataDirResolver.Resolve(configured: null, environment, localAppData: "", _binaries);

        // Assert
        resolved.Should().Be(Path.Combine(_binaries, "data"));
    }

    private static Func<string, string?> Environment(string? dataDir, bool inContainer) => name => name switch
    {
        "STRATOS_DATA_DIR" => dataDir,
        "DOTNET_RUNNING_IN_CONTAINER" => inContainer ? "true" : null,
        _ => null,
    };
}
