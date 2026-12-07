// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ffmpeg;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Storage;
using Stratos.Core.Streaming;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Probing;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Streaming;

/// <summary>
/// The <c>bitrate.measure</c> job (ENG-04): measures the video bitrate of one item whose file states none, and stores it.
/// <see cref="VideoBitrateRequest"/> queues it when the item is played.
/// </summary>
/// <remarks>
/// It is not analysis (<see cref="IsAnalysis"/>): it reads a few seconds of video, and the playback that asked for it, which
/// may well be a transcode, would otherwise hold it back. A file that cannot be measured after the last attempt is marked,
/// so it is not tried again until it changes; a busy server, a missing FFmpeg and an offline share mark nothing.
/// </remarks>
/// <param name="items">Loads the item and its streams.</param>
/// <param name="libraries">Finds the item's root.</param>
/// <param name="rootResolver">Turns the root into a storage root with its logon.</param>
/// <param name="inputs">Turns the root and path into what ffprobe reads.</param>
/// <param name="meter">Measures the rate.</param>
/// <param name="store">Keeps the outcome, per version of the file.</param>
internal sealed class VideoBitrateJobHandler(
    IMediaItemRepository items,
    ILibraryRepository libraries,
    IStorageRootResolver rootResolver,
    IMediaInputResolver inputs,
    IVideoBitrateMeter meter,
    IVideoBitrateStore store) : IBackgroundJobHandler
{
    private const int Attempts = 3;

    /// <inheritdoc/>
    public string Kind => VideoBitrateRequest.JobKind;

    /// <inheritdoc/>
    public int MaxAttempts => Attempts;

    /// <inheritdoc/>
    public bool IsAnalysis => false;

    /// <inheritdoc/>
    public async Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.ItemId is not { } itemId)
        {
            return BackgroundJobResult.Fail("A bitrate measurement job needs an item.");
        }

        // The version is read before the file, so a file that changes during the run is not marked.
        if (await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { RootId: { } rootId, Path: { } path } item
            || await store.GetUnmeasuredVersionAsync(itemId, cancellationToken).ConfigureAwait(false) is not { } version)
        {
            return BackgroundJobResult.Success;
        }

        // A probe since the request may have found a stated rate.
        var streams = await items.GetStreamsAsync(itemId, cancellationToken).ConfigureAwait(false);
        if (streams.FirstOrDefault(stream => stream.Kind == MediaStreamKind.Video) is not { Bitrate: null } video)
        {
            return BackgroundJobResult.Success;
        }

        var library = await libraries.GetByIdAsync(item.LibraryId, cancellationToken).ConfigureAwait(false);
        if (library?.Roots.FirstOrDefault(each => each.Id == rootId) is not { } root)
        {
            return BackgroundJobResult.Success;
        }

        var resolved = await inputs.ResolveAsync(await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), path, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            // A file that is gone is the scan's business; an offline share passes.
            return StorageErrors.IsOffline(resolved.Error)
                ? BackgroundJobResult.RetryLater($"The file's share is offline ({resolved.Error.Code}).")
                : BackgroundJobResult.Fail($"The file cannot be opened ({resolved.Error.Code}).");
        }

        using var lease = resolved.Value;
        var measured = await meter.MeasureAsync(lease.Input, video.Index, item.DurationMs, cancellationToken).ConfigureAwait(false);
        if (measured.IsSuccess)
        {
            await store.SaveAsync(itemId, video.Index, version, measured.Value, cancellationToken).ConfigureAwait(false);
            return BackgroundJobResult.Success;
        }

        var error = $"The video bitrate could not be measured ({measured.Error.Code}).";
        if (measured.Error.Code != FfmpegErrors.FailedCode && measured.Error.Code != FfmpegErrors.TimedOut.Code)
        {
            return BackgroundJobResult.RetryLater(error);
        }

        // A share may drop a read in the middle, so even a failed run is tried again before the file is marked.
        if (context.Attempt < Attempts)
        {
            return BackgroundJobResult.RetryLater(error);
        }

        await store.SaveAsync(itemId, video.Index, version, null, cancellationToken).ConfigureAwait(false);
        return BackgroundJobResult.Fail(error);
    }
}
