// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Worker;
using Stratos.Sdk;

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>SDK authors receive an early validation error rather than an invalid protocol advertisement.</summary>
public sealed class WorkerDefinitionTests
{
    /// <summary>A valid public-contract provider can be hosted without server types.</summary>
    [Fact]
    public void Validate_ProviderDefinition_AcceptsPublicContracts()
    {
        var definition = Definition();
        var act = () => WorkerHost.Validate(definition);
        act.Should().NotThrow();
    }

    /// <summary>Duplicate provider names cannot lead to an ambiguous lookup.</summary>
    [Fact]
    public void Validate_DuplicateNames_Throws()
    {
        var definition = Definition();
        var act = () => WorkerHost.Validate(definition with { Providers = [definition.Providers[0], definition.Providers[0]] });
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>An unsupported advertised kind is rejected at startup.</summary>
    [Fact]
    public void Validate_UnsupportedKind_Throws()
    {
        var definition = Definition();
        definition.Providers[0].Provider.Supports(ItemKind.Movie).Returns(false);
        var act = () => WorkerHost.Validate(definition);
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Identity and version match the public plugin manifest grammar.</summary>
    /// <param name="id">The invalid identifier.</param>
    /// <param name="version">The invalid version.</param>
    [Theory]
    [InlineData("invalid id", "1.0.0")]
    [InlineData("sample_worker", "not-a-version")]
    public void Validate_InvalidIdentity_Throws(string id, string version)
    {
        var act = () => WorkerHost.Validate(Definition() with { PluginId = id, PluginVersion = version });
        act.Should().Throw<ArgumentException>();
    }

    private static WorkerDefinition Definition()
    {
        var provider = Substitute.For<IMetadataProvider>();
        provider.Name.Returns("sample");
        provider.MediaType.Returns(MediaType.Video);
        provider.Priority.Returns(100);
        provider.Supports(Arg.Any<ItemKind>()).Returns(true);
        return new WorkerDefinition("sample_worker", "1.0.0", [new WorkerMetadataProvider(provider, [ItemKind.Movie])]);
    }
}
