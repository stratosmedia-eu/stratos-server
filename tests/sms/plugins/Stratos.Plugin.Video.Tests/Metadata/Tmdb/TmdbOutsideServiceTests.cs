// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Net;
using Stratos.Plugin.Video.Metadata.Tmdb;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>Tests what the plugin tells the admin's "outside services" view about TMDb (D-25).</summary>
public sealed class TmdbOutsideServiceTests
{
    /// <summary>Verifies that TMDb is listed as switched off while no API key is set, and as on once there is one, with both of its hosts.</summary>
    /// <param name="apiKey">The configured key.</param>
    /// <param name="enabled">Whether TMDb is contacted.</param>
    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("a-test-key", true)]
    public void Describe_ApiKey_DecidesWhetherTmdbIsOn(string apiKey, bool enabled)
    {
        // Arrange
        var options = Options.Create(new TmdbOptions { ApiKey = apiKey });
        var source = new TmdbOutsideService(options, NewClient(options, storedKey: false));

        // Act
        var service = source.Describe().Should().ContainSingle().Subject;

        // Assert
        service.Key.Should().Be("tmdb");
        service.Enabled.Should().Be(enabled);
        service.Hosts.Should().Equal("api.themoviedb.org", "image.tmdb.org");
    }

    /// <summary>Verifies that TMDb is listed as on when the admin stored a key in the settings, although the configuration has none (VID-02.1).</summary>
    [Fact]
    public void Describe_KeyStoredInSettings_TmdbIsOn()
    {
        // Arrange
        var options = Options.Create(new TmdbOptions());
        var source = new TmdbOutsideService(options, NewClient(options, storedKey: true));

        // Act
        var service = source.Describe().Should().ContainSingle().Subject;

        // Assert
        service.Enabled.Should().BeTrue();
    }

    private static TmdbClient NewClient(IOptions<TmdbOptions> options, bool storedKey)
    {
        var keys = Substitute.For<IProviderKeyStore>();
        keys.Contains("tmdb").Returns(storedKey);
        return new TmdbClient(Substitute.For<IHttpClientFactory>(), options, TimeProvider.System, NullLogger<TmdbClient>.Instance, keys);
    }
}
