// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Tests.Configuration;

/// <summary>Tests for <see cref="ServerNaming"/>.</summary>
public sealed class ServerNamingTests
{
    /// <summary>A configured name is kept (trimmed), whatever the machine is called.</summary>
    [Fact]
    public void Resolve_ConfiguredName_IsKept()
    {
        ServerNaming.Resolve("  Living room  ", "box").Should().Be("Living room");
    }

    /// <summary>With no configured name the cleaned host name is used.</summary>
    /// <param name="machine">The host name.</param>
    /// <param name="expected">The derived name.</param>
    [Theory]
    [InlineData("nas-01", "nas-01")]
    [InlineData("nas.local", "nas")]
    [InlineData("my pc!!", "mypc")]
    [InlineData("a--b__c", "a-b_c")]
    [InlineData("-x-", "x")]
    public void Resolve_NoConfiguredName_UsesCleanedMachineName(string machine, string expected)
    {
        ServerNaming.Resolve("", machine).Should().Be(expected);
    }

    /// <summary>An unusable or missing machine name falls back to the fixed default.</summary>
    /// <param name="machine">The host name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("!!!")]
    [InlineData("3f2a9c1b7d4e")]
    [InlineData("3f2a9c1b7d4e3f2a9c1b7d4e3f2a9c1b7d4e3f2a9c1b7d4e3f2a9c1b7d4e1234")]
    public void Resolve_UnusableMachineName_UsesDefault(string? machine)
    {
        ServerNaming.Resolve(null, machine).Should().Be(StratosOptions.DefaultServerName);
    }

    /// <summary>A very long host name is cut to the length limit.</summary>
    [Fact]
    public void Resolve_LongMachineName_IsLimited()
    {
        ServerNaming.Resolve("", new string('a', 80)).Should().HaveLength(ServerNaming.MaxLength);
    }
}
