// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.MediaServer.Tests.ServerInfo;

/// <summary>
/// Keeps the admin's outside-services list complete (D-25): every named HTTP client that connects through
/// <see cref="GuardedHttp"/> must be paired with an <see cref="IOutsideServiceSource"/> that describes it.
/// </summary>
public sealed class OutsideServiceCoverageTests
{
    /// <summary>
    /// The outside service each guarded client belongs to, by the client's name. A new guarded client fails the test until it
    /// is added here <em>and</em> some registered source describes the key.
    /// </summary>
    private static readonly Dictionary<string, string> _serviceOfClient = new(StringComparer.Ordinal)
    {
        ["stratos-tmdb"] = "tmdb",
        ["stratos-images"] = "tmdb", // artwork downloads: TMDb's image host is listed under TMDb
        ["stratos-musicbrainz"] = "musicbrainz",
        ["stratos-lrclib"] = "lrclib",
        ["stratos-omdb"] = "omdb",
        ["Stratos.Plugin.Podcasts.Feeds"] = "podcast-feeds",
        ["orbit"] = "orbit",
    };

    /// <summary>
    /// Verifies that every named HTTP client built on <see cref="GuardedHttp"/> is known to this test and that a registered
    /// source describes the service it belongs to, so that no outbound client can be missing from the admin's list.
    /// </summary>
    [Fact]
    public void GuardedHttpClients_AllRegistered_EachHasAnOutsideServiceSource()
    {
        // Arrange
        using var host = TestHost.Create();
        using var app = host.Build();
        var services = app.Services.GetServices<IOutsideServiceSource>().SelectMany(source => source.Describe()).ToArray();
        var described = services.Select(service => service.Key).ToHashSet(StringComparer.Ordinal);
        var names = app.Services.GetServices<IConfigureOptions<HttpClientFactoryOptions>>()
            .OfType<ConfigureNamedOptions<HttpClientFactoryOptions>>()
            .Select(configure => configure.Name)
            .OfType<string>()
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        // Act
        var guarded = names.Where(name => UsesGuardedHandler(app.Services, name)).Order(StringComparer.Ordinal).ToArray();

        // Assert
        guarded.Should().NotBeEmpty("the host registers guarded clients, and this test must see them");
        guarded.Where(name => !_serviceOfClient.ContainsKey(name)).Should().BeEmpty(
            "a guarded client needs an IOutsideServiceSource and a line in the map of this test (D-25)");
        guarded.Select(name => _serviceOfClient[name]).Where(key => !described.Contains(key)).Should().BeEmpty(
            "every guarded client's service must be described by a registered IOutsideServiceSource");
        services.Should().OnlyContain(service => !string.IsNullOrWhiteSpace(service.PurposeKey) || !string.IsNullOrWhiteSpace(service.Purpose),
            "the plugin contract must give each built-in outside service a translated purpose key or English fallback");
    }

    private static bool UsesGuardedHandler(IServiceProvider services, string name)
    {
        var options = services.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(name);
        var builder = services.GetRequiredService<HttpMessageHandlerBuilder>();
        builder.Name = name;
        foreach (var action in options.HttpMessageHandlerBuilderActions)
        {
            action(builder);
        }

        // GuardedHttp.CreateHandler sets a connect callback that belongs to its internal GuardedConnect type.
        return builder.PrimaryHandler is SocketsHttpHandler { ConnectCallback.Method.DeclaringType.Name: "GuardedConnect" };
    }
}
