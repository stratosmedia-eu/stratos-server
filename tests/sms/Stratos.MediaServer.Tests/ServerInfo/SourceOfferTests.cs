// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Http.Json;
using Stratos.MediaServer.ServerInfo;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.ServerInfo;

/// <summary>The AGPL source offer (HOST-08): the address in <c>system/info</c> and the warning for a modified build.</summary>
public sealed class SourceOfferTests
{
    private const string Repo = "https://example.org/stratos/";

    /// <summary>Verifies the address: a release points at its tag, a pre-release or modified build at its commit, and no repository at nothing.</summary>
    /// <param name="version">The informational version.</param>
    /// <param name="dirty">The build's dirty flag.</param>
    /// <param name="expected">The expected address.</param>
    [Theory]
    [InlineData("0.2.0+abc123", "false", "https://example.org/stratos/tree/v0.2.0")]
    [InlineData("0.2.0", null, "https://example.org/stratos/tree/v0.2.0")]
    [InlineData("0.2.1-alpha.0.5+abc123", "false", "https://example.org/stratos/tree/abc123")]
    [InlineData("0.2.0+abc123", "true", "https://example.org/stratos/tree/abc123")]
    [InlineData("0.2.1-alpha.0.5", null, "https://example.org/stratos")]
    public void Resolve_Build_PointsAtTheExactSource(string version, string? dirty, string expected)
    {
        // Act
        var offer = SourceOffer.Resolve(version, Repo, dirty, null);

        // Assert
        offer.Url.Should().Be(expected);
    }

    /// <summary>Verifies that the setting wins, and that only an unchanged official address on a build with local changes is flagged.</summary>
    [Fact]
    public void Resolve_SettingAndModifiedBuild_OnlyFlagsTheOfficialAddress()
    {
        // Act
        var official = SourceOffer.Resolve("0.2.0+abc", Repo, "true", null);
        var overridden = SourceOffer.Resolve("0.2.0+abc", Repo, "true", " https://git.example.net/me/stratos ");
        var overriddenToOfficial = SourceOffer.Resolve("0.2.0+abc", Repo, "true", "https://example.org/stratos/tree/main");
        var clean = SourceOffer.Resolve("0.2.0+abc", Repo, "false", null);
        var unknown = SourceOffer.Resolve("0.2.0+abc", Repo, null, null);
        var noRepository = SourceOffer.Resolve("0.2.0+abc", null, "true", null);

        // Assert
        official.IsModifiedOfficial.Should().BeTrue();
        overridden.Should().Be(new SourceOffer("https://git.example.net/me/stratos", false));
        overriddenToOfficial.IsModifiedOfficial.Should().BeTrue();
        clean.IsModifiedOfficial.Should().BeFalse();
        unknown.IsModifiedOfficial.Should().BeFalse();
        noRepository.Should().Be(new SourceOffer(null, false));
    }

    /// <summary>Verifies that <c>system/info</c> carries the source address of the running build and that <c>Stratos:SourceUrl</c> replaces it.</summary>
    [Fact]
    public async Task GetInfo_SourceUrl_IsTheBuildsAddressOrTheSetting()
    {
        // Arrange
        using var plain = TestHost.Create();
        using var custom = TestHost.Create("--Stratos:SourceUrl=https://git.example.net/me/stratos");
        await using var first = await plain.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await using var second = await custom.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var defaultInfo = await first.Client.GetFromJsonAsync<ServerInfoDto>("/api/v1/system/info", TestContext.Current.CancellationToken);
        var customInfo = await second.Client.GetFromJsonAsync<ServerInfoDto>("/api/v1/system/info", TestContext.Current.CancellationToken);

        // Assert
        defaultInfo!.SourceUrl.Should().StartWith("https://github.com/stratosmedia-eu/Stratos");
        customInfo!.SourceUrl.Should().Be("https://git.example.net/me/stratos");
    }
}
