// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Transcoding;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.JellyfinCompat;

namespace Stratos.MediaServer.Tests;

/// <summary>
/// Builds the real host for a test: its own data directory under the temp folder, loopback ports chosen
/// by Kestrel, and no database configuration, so the host
/// is on its default: SQLite in the data directory.
/// </summary>
internal sealed class TestHost : IDisposable
{
    private const int DynamicAdminPortMarker = 1;

    internal const int DynamicCompatPortMarker = 2;

    /// <summary>The environment variable that lets a test probe this machine's GPU with the real FFmpeg (GAPS #120).</summary>
    internal const string HardwareVariable = "STRATOS_TEST_HW";

    private TestHost(string dataDir, WebApplicationBuilder builder)
    {
        DataDir = dataDir;
        Builder = builder;
    }

    /// <summary>Gets the data directory of this host. It does not exist until the host is built.</summary>
    public string DataDir { get; }

    /// <summary>Gets the builder, for tests that add services before building.</summary>
    public WebApplicationBuilder Builder { get; }

    /// <summary>Creates the builder the way <c>Program</c> does, plus the test settings.</summary>
    /// <param name="extraArgs">More command-line arguments; they win over the test settings.</param>
    /// <returns>The test host.</returns>
    public static TestHost Create(params string[] extraArgs) => Create(null, extraArgs);

    /// <summary>Creates a host builder that has the given plugins instead of the built-in ones.</summary>
    /// <param name="plugins">The plugins of the host, or <c>null</c> for the built-in ones.</param>
    /// <param name="extraArgs">Further command-line arguments; they win over the defaults.</param>
    /// <returns>The test host; dispose it to delete the data directory.</returns>
    public static TestHost Create(IReadOnlyList<IStratosPlugin>? plugins, params string[] extraArgs)
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
        string[] args =
        [
            "--environment=Testing",
            $"--Stratos:DataDir={dataDir}",

            // The media port first: RunningHost's client starts there and goes to the administration port for administration routes.
            "--urls=http://127.0.0.1:0;http://127.0.0.1:0",
            $"--Stratos:Admin:HttpPort={DynamicAdminPortMarker}",

            // No test host answers LAN discovery: the UDP port is one per machine, and tests run in parallel.
            "--Plugins:jellyfin_compat:Discovery:Enabled=false",
            "--Mdns:Enabled=false",

            // No test reaches the internet: the music plugin's MusicBrainz lookups and Cover Art Archive are off (MUS-03).
            "--Plugins:music:MusicBrainz:Enabled=false",

            // No test host scans by itself: a scan started by the watcher would race the test's own. LibraryWatchTests turn it on.
            "--Stratos:Scan:Watch=false",
            // A test that sets its own addresses also gets a Kestrel-assigned administration port.
            .. extraArgs.Select(arg => arg.StartsWith("--urls=", StringComparison.Ordinal) ? $"{arg};http://127.0.0.1:0" : arg),
        ];
        var builder = plugins is null ? StratosHost.CreateBuilder(args) : StratosHost.CreateBuilder(args, plugins);
        if (!HardwareAllowed)
        {
            RemoveStartupProbe(builder.Services);
        }

        return new TestHost(dataDir, builder);
    }

    /// <summary>Gets whether this run may probe the GPU: only when <see cref="HardwareVariable"/> is <c>1</c>.</summary>
    internal static bool HardwareAllowed => Environment.GetEnvironmentVariable(HardwareVariable) == "1";

    /// <summary>
    /// Removes the background probe the host starts on every start-up. Without it a test host runs the real FFmpeg against the
    /// machine's GPU (GAPS #120); the tests that need the matrix replace <c>IFfmpegRunner</c> with a fake instead.
    /// </summary>
    /// <param name="services">The services of the host builder.</param>
    private static void RemoveStartupProbe(IServiceCollection services)
    {
        for (var index = services.Count - 1; index >= 0; index--)
        {
            if (services[index].ImplementationType == typeof(TranscodingProbeScheduler))
            {
                services.RemoveAt(index);
            }
        }
    }

    /// <summary>Builds the host.</summary>
    /// <returns>The built host; the caller disposes it.</returns>
    public WebApplication Build() => StratosHost.Build(Builder);

    /// <summary>
    /// Builds the host, lets the test map extra endpoints, starts it on loopback ports chosen by Kestrel, and returns a client for it.
    /// The client sends administration routes to the administration port (<see cref="AdminPortRoutingHandler"/>).
    /// </summary>
    /// <param name="mapEndpoints">Maps test-only endpoints before the host starts.</param>
    /// <param name="cancellationToken">Token to cancel the start-up.</param>
    /// <returns>The running host; the caller disposes it.</returns>
    public async Task<RunningHost> StartAsync(Action<WebApplication>? mapEndpoints = null, CancellationToken cancellationToken = default)
    {
        var app = Build();
        mapEndpoints?.Invoke(app);
        await app.StartAsync(cancellationToken);
        var adminOptions = app.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value;
        if (adminOptions.HttpPort == DynamicAdminPortMarker && app.Urls.Count >= 2)
        {
            adminOptions.HttpPort = new Uri(app.Urls.Last()).Port;
        }

        var compatOptions = app.Services.GetService<IOptions<JellyfinCompatOptions>>()?.Value;
        if (compatOptions?.HttpPort == DynamicCompatPortMarker && app.Urls.Count >= 3)
        {
            compatOptions.HttpPort = new Uri(app.Urls.ElementAt(^2)).Port;
        }

        var client = new HttpClient(new AdminPortRoutingHandler(app)) { BaseAddress = new Uri(app.Urls.First()) };
        return new RunningHost(app, client);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(DataDir))
        {
            Directory.Delete(DataDir, recursive: true);
        }
    }
}
