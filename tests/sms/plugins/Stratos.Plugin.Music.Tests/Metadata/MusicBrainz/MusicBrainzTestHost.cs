// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Plugin.Music.Metadata.MusicBrainz;

namespace Stratos.Plugin.Music.Tests.Metadata.MusicBrainz;

/// <summary>The MusicBrainz client as the plugin registers it (pipeline, rate limit, cache), with a fake service behind it.</summary>
internal sealed class MusicBrainzTestHost : IDisposable
{
    private readonly ServiceProvider _services;

    private MusicBrainzTestHost(FakeHttpHandler handler, ServiceProvider services)
    {
        Handler = handler;
        _services = services;
        Client = services.GetRequiredService<MusicBrainzClient>();
    }

    /// <summary>Gets the fake service.</summary>
    public FakeHttpHandler Handler { get; }

    /// <summary>Gets the client.</summary>
    public MusicBrainzClient Client { get; }

    /// <summary>Creates a host.</summary>
    /// <param name="settings">Settings below <c>MusicBrainz:</c>; the defaults here make retries fast and the pace 10 ms.</param>
    /// <returns>The host.</returns>
    public static MusicBrainzTestHost Create(IReadOnlyDictionary<string, string?>? settings = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["MusicBrainz:BaseUrl"] = "https://musicbrainz.test/ws/2/",
            ["MusicBrainz:RetryBaseDelay"] = "00:00:00.001",
            ["MusicBrainz:MinRequestInterval"] = "00:00:00.010",
            ["MusicBrainz:Contact"] = "admin@example.test",
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            values[$"MusicBrainz:{key}"] = value;
        }

        var handler = new FakeHttpHandler();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMusicBrainz(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddHttpClient(MusicBrainzClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return new MusicBrainzTestHost(handler, services.BuildServiceProvider());
    }

    /// <inheritdoc/>
    public void Dispose() => _services.Dispose();
}
