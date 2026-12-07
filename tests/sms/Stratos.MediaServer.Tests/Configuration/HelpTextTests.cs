// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Tests.Configuration;

/// <summary>Tests the <c>--help</c> output.</summary>
public sealed class HelpTextTests
{
    /// <summary>Verifies which arguments ask for the help text.</summary>
    /// <param name="argument">One command-line argument.</param>
    /// <param name="expected">Whether it asks for help.</param>
    [Theory]
    [InlineData("--help", true)]
    [InlineData("-h", true)]
    [InlineData("-?", true)]
    [InlineData("--Stratos:HttpPort=9000", false)]
    public void IsRequested_Argument_IsRecognized(string argument, bool expected)
    {
        // Act
        var requested = HelpText.IsRequested([argument]);

        // Assert
        requested.Should().Be(expected);
    }

    /// <summary>Verifies that the help text names every configuration key the server reads.</summary>
    [Fact]
    public void Write_Always_ListsEveryConfigurationKey()
    {
        // Arrange
        using var writer = new StringWriter();
        var keys = typeof(StratosOptions).GetProperties().Select(property => $"Stratos:{property.Name}")
            .Concat(typeof(Stratos.Core.Database.DatabaseOptions).GetProperties().Select(property => $"Database:{property.Name}"))
            .Concat(["Plugins:<id>:Enabled", "Plugins:<MediaType>:Provider"]);

        // Act
        HelpText.Write(writer);

        // Assert
        writer.ToString().Should().ContainAll(keys).And.Contain("STRATOS_DATA_DIR");
    }
}
