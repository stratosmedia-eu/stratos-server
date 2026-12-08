// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Configuration;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Trickplay;

/// <summary>
/// Makes the trickplay sprites of one video item (TRK-02): one WebP sheet per 100 thumbnails (10 × 10, 320 px wide, one every
/// 10 s), written to <c>{CacheDir}/trickplay/{item}/</c> with a <see cref="TrickplayManifest"/>.
/// </summary>
/// <remarks>
/// Runs as a low-priority analysis job (TRK-01), so it pauses during transcodes and quiet hours. It is idempotent: when the
/// manifest's fingerprint (path, modification time, settings) is current the job ends at once, so it may be queued after every
/// scan; when the file changed, new sheets are made in a temporary folder and replace the old ones in one step. FFmpeg writes
/// the sheets through <see cref="IFfmpegRunner"/> (an <c>fps</c>, <c>scale</c> and <c>tile</c> filter chain).
/// </remarks>
/// <param name="items">Reads the item and its streams.</param>
/// <param name="libraries">Reads the root the item's file is on.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="inputs">Gives FFmpeg the file.</param>
/// <param name="runner">Runs FFmpeg.</param>
/// <param name="options">The server options (cache folder).</param>
/// <param name="logger">The log.</param>
internal sealed partial class TrickplayJobHandler(
    IMediaItemRepository items,
    ILibraryRepository libraries,
    IStorageRootResolver rootResolver,
    IMediaInputResolver inputs,
    IFfmpegRunner runner,
    IOptions<StratosOptions> options,
    ILogger<TrickplayJobHandler> logger) : IBackgroundJobHandler
{
    /// <summary>The kind of the job.</summary>
    public const string JobKind = "trickplay.generate";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    /// <inheritdoc/>
    public string Kind => JobKind;

    /// <inheritdoc/>
    public async Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.ItemId is not { } itemId)
        {
            return BackgroundJobResult.Fail("A trickplay job needs an item.");
        }

        if (await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { RootId: { } rootId, Path: { } path, DurationMs: > 0 } item
            || !IsVideo(item.Kind))
        {
            return BackgroundJobResult.Success;
        }

        var video = (await items.GetStreamsAsync(itemId, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(stream => stream.Kind == MediaStreamKind.Video && stream.Width > 0 && stream.Height > 0);
        if (video is null)
        {
            return BackgroundJobResult.Success;
        }

        var fingerprint = Fingerprint(path, item.DateModified);
        var directory = Path.Combine(options.Value.CacheDir, "trickplay", itemId.ToString("N", CultureInfo.InvariantCulture));
        if (await ReadManifestAsync(directory, cancellationToken).ConfigureAwait(false) is { } current && current.Fingerprint == fingerprint)
        {
            return BackgroundJobResult.Success;
        }

        var libraryRoot = (await libraries.ListAsync(cancellationToken).ConfigureAwait(false)).SelectMany(library => library.Roots).FirstOrDefault(root => root.Id == rootId);
        if (libraryRoot is null)
        {
            return BackgroundJobResult.Fail("The item's root no longer exists.");
        }

        var resolved = await inputs.ResolveAsync(await rootResolver.ResolveAsync(libraryRoot, cancellationToken).ConfigureAwait(false), path, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return StorageErrors.IsOffline(resolved.Error) ? BackgroundJobResult.RetryLater(resolved.Error.Code) : BackgroundJobResult.Fail(resolved.Error.Code);
        }

        var staging = directory + ".tmp-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        try
        {
            using var lease = resolved.Value;
            var width = TrickplayManifest.DefaultThumbnailWidth;
            var run = await runner.RunAsync(
                Command(lease.Input, staging, width),
                new FfmpegRunOptions { Progress = new Progress<FfmpegProgress>(progress => Report(context, progress, item.DurationMs.Value)) },
                cancellationToken).ConfigureAwait(false);
            if (run.IsFailure)
            {
                LogFailed(logger, itemId, run.Error.Code);
                return StorageErrors.IsOffline(run.Error) ? BackgroundJobResult.RetryLater(run.Error.Code) : BackgroundJobResult.Fail(run.Error.Code);
            }

            var sheets = Directory.GetFiles(staging, "sheet-*.webp").Length;
            if (sheets == 0)
            {
                return BackgroundJobResult.Fail("FFmpeg made no sprite sheet.");
            }

            var perSheet = TrickplayManifest.DefaultColumns * TrickplayManifest.DefaultRows;
            var count = (int)Math.Min(sheets * (long)perSheet, ((item.DurationMs.Value - 1) / TrickplayManifest.DefaultIntervalMs) + 1);
            var manifest = new TrickplayManifest(
                fingerprint,
                TrickplayManifest.DefaultIntervalMs,
                width,
                ThumbnailHeight(width, video.Width!.Value, video.Height!.Value),
                TrickplayManifest.DefaultColumns,
                TrickplayManifest.DefaultRows,
                count,
                sheets);
            await File.WriteAllTextAsync(Path.Combine(staging, TrickplayManifest.FileName), JsonSerializer.Serialize(manifest, _json), cancellationToken).ConfigureAwait(false);
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }

            Directory.Move(staging, directory);
            context.Progress.Report(1);
            return BackgroundJobResult.Success;
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }

    /// <summary>Gets whether the item is a kind that has a video picture to take thumbnails from.</summary>
    /// <param name="kind">The item's kind.</param>
    /// <returns><c>true</c> for films, episodes, and home videos.</returns>
    internal static bool IsVideo(ItemKind kind) => kind == ItemKind.Movie || kind == ItemKind.MoviePart || kind == ItemKind.Episode || kind == ItemKind.HomeVideo;

    /// <summary>Reads the manifest of an item's sprites.</summary>
    /// <param name="directory">The item's sprite folder.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The manifest, or <c>null</c> when there are no sprites (or the manifest is unreadable, which counts as none).</returns>
    internal static async Task<TrickplayManifest?> ReadManifestAsync(string directory, CancellationToken cancellationToken)
    {
        var file = Path.Combine(directory, TrickplayManifest.FileName);
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(file);
            return await JsonSerializer.DeserializeAsync<TrickplayManifest>(stream, _json, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Gets the height FFmpeg's <c>scale=w:-2</c> gives a thumbnail: proportional, rounded to an even number.</summary>
    /// <param name="thumbnailWidth">The thumbnail width.</param>
    /// <param name="videoWidth">The video width.</param>
    /// <param name="videoHeight">The video height.</param>
    /// <returns>The thumbnail height.</returns>
    internal static int ThumbnailHeight(int thumbnailWidth, int videoWidth, int videoHeight) =>
        Math.Max(2, (int)Math.Round(thumbnailWidth * (double)videoHeight / videoWidth / 2, MidpointRounding.AwayFromZero) * 2);

    private static FfmpegCommand Command(MediaInput input, string folder, int width)
    {
        var chain = FilterGraph.Of(
            new Filter("fps").With("fps", string.Create(CultureInfo.InvariantCulture, $"1/{TrickplayManifest.DefaultIntervalMs / 1000}")),
            new Filter("scale").With("w", width).With("h", -2),
            new Filter("tile").With("layout", string.Create(CultureInfo.InvariantCulture, $"{TrickplayManifest.DefaultColumns}x{TrickplayManifest.DefaultRows}")));
        return new FfmpegCommandBuilder(FfmpegJobKind.Transcode)
            .Overwrite()
            .WithProgress()
            .Input(input)
            .Output(MediaOutput.ToFile(Path.Combine(folder, "sheet-%d.webp")), output => output
                .Map(0, StreamKind.Video, 0, optional: false)
                .VideoFilter(chain)
                .VideoCodec(new FfmpegCodec("libwebp"))
                .Option("-quality", "70")
                .Option("-start_number", "0")
                .Format("image2"))
            .Build();
    }

    private static string Fingerprint(string path, DateTimeOffset modified) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"v1|{TrickplayManifest.DefaultIntervalMs}|{TrickplayManifest.DefaultThumbnailWidth}|{TrickplayManifest.DefaultColumns}x{TrickplayManifest.DefaultRows}|{path}|{modified.UtcTicks}"))))[..24];

    private static void Report(BackgroundJobContext context, FfmpegProgress progress, long durationMs)
    {
        if (progress.OutTimeMs is { } done)
        {
            context.Progress.Report(Math.Clamp(done / (double)durationMs, 0, 0.99));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Trickplay for item {ItemId} failed ({Code}).")]
    private static partial void LogFailed(ILogger logger, Guid itemId, string code);
}
