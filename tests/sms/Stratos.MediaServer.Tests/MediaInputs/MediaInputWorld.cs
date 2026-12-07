// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.MediaInputs;
using Stratos.Storage.Local;

namespace Stratos.MediaServer.Tests.MediaInputs;

/// <summary>
/// The services of the media input resolver as the host registers them, with a local provider, a non-local test
/// provider (<see cref="RemoteStorageProvider"/>), the real FFmpeg runner, and a log that keeps everything.
/// </summary>
internal sealed class MediaInputWorld : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    /// <summary>Initializes a new instance of the <see cref="MediaInputWorld"/> class.</summary>
    public MediaInputWorld()
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Log));
        services.AddSingleton<IStorageProvider, LocalStorageProvider>();
        services.AddSingleton<IStorageProvider>(Remote);
        services.AddStratosMediaEngine();
        services.AddStratosMediaInputs();
        _services = services.BuildServiceProvider();
    }

    /// <summary>Gets the non-local provider.</summary>
    public RemoteStorageProvider Remote { get; } = new();

    /// <summary>Gets everything logged, at every level.</summary>
    public CollectingLoggerProvider Log { get; } = new();

    /// <summary>Gets the resolver under test.</summary>
    public IMediaInputResolver Resolver => _services.GetRequiredService<IMediaInputResolver>();

    /// <summary>Gets the loopback listener.</summary>
    public LoopbackMediaServer Server => _services.GetRequiredService<LoopbackMediaServer>();

    /// <summary>Gets the open leases.</summary>
    public LoopbackMediaLeases Leases => _services.GetRequiredService<LoopbackMediaLeases>();

    /// <summary>Gets the FFmpeg runner.</summary>
    public IFfmpegRunner Runner => _services.GetRequiredService<IFfmpegRunner>();

    /// <summary>Skips the test when FFmpeg and ffprobe are not installed.</summary>
    /// <returns>A task that completes when the check is done.</returns>
    public async Task RequireFfmpegAsync()
    {
        var discovery = await _services.GetRequiredService<IFfmpegProvider>().GetAsync();
        Assert.SkipWhen(
            discovery.Toolchain is null,
            $"FFmpeg is not installed (set STRATOS_FFMPEG_PATH or put ffmpeg and ffprobe on the PATH); the real-FFmpeg media input test was skipped. {discovery.Message}");
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _services.DisposeAsync();
}
