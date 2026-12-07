// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Stratos.Core.Ffmpeg;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Inputs;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaEngine.Probing;

/// <summary>
/// The probing phase of the scan (ENG-03): reads an item's file with ffprobe and stores its running time and streams.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is skipped, not failed</b> (the item goes on to the next phase): a server without FFmpeg
/// (<see cref="FfmpegErrors.Unavailable"/>), a file ffprobe cannot read (the later phases do not need its streams), a root on a network share (an SMB file has no local path; NSRC-04 will give
/// it a loopback input), an item that is a folder, and libraries of ebooks and comics, which ffprobe does not read. Each
/// skip is logged with its reason.
/// </para>
/// <para>
/// <b>What is retried</b>: a timeout or no free probe slot. The pipeline waits longer each time.
/// </para>
/// <para>Chapters are read by the prober but not stored: Core has no chapter model yet.</para>
/// </remarks>
/// <param name="prober">Reads the file.</param>
/// <param name="inputs">Turns the item's root and path into what FFmpeg reads: a local path or a loopback URL (NSRC-04).</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="items">Stores the streams and the running time.</param>
/// <param name="logger">The log for skips.</param>
public sealed partial class ProbeScanStage(IMediaProber prober, IMediaInputResolver inputs, IStorageRootResolver rootResolver, IMediaItemRepository items, ILogger<ProbeScanStage> logger) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.Probing;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType is MediaType.Ebook or MediaType.Comic or MediaType.Photo || item.RootId is not { } rootId || item.Path is not { } path)
        {
            return Result.Success();
        }

        var root = library.Roots.FirstOrDefault(each => each.Id == rootId);
        if (root is null)
        {
            return Result.Success();
        }

        // Local roots give FFmpeg the file path, every other root (SMB) a short-lived loopback URL (NSRC-04); the lease is
        // revoked when the probe is done. The root is read the way the scan reads it, with its stored logon.
        var resolved = await inputs.ResolveAsync(await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), path, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            // An offline share is tried again by the next run of the stage and marks nothing missing; a file that is gone
            // or is no file is the scan's business, not the probe's.
            if (StorageErrors.IsOffline(resolved.Error))
            {
                return resolved.Error;
            }

            LogSkipped(item.Id, "its file cannot be opened (" + resolved.Error.Code + ")");
            return Result.Success();
        }

        using var lease = resolved.Value;
        var probed = await prober.ProbeAsync(lease.Input, cancellationToken).ConfigureAwait(false);
        if (probed.IsFailure)
        {
            if (probed.Error.Code == FfmpegErrors.Unavailable.Code)
            {
                LogSkipped(item.Id, "FFmpeg is not available on this server");
                return Result.Success();
            }

            // A file ffprobe cannot read will not be readable on the next try either, and its metadata and images do not
            // need the streams, so the item goes on. A busy or timed-out probe is retried.
            if (probed.Error.Code == FfmpegErrors.FailedCode)
            {
                LogSkipped(item.Id, "ffprobe could not read the file");
                return Result.Success();
            }

            return probed.Error;
        }

        var info = probed.Value;
        var replaced = await items.ReplaceStreamsAsync(item.Id, info.StoredStreams, cancellationToken).ConfigureAwait(false);
        if (replaced.IsFailure || info.DurationMs is not { } duration || duration == item.DurationMs)
        {
            return replaced;
        }

        var changed = item.WithDuration(duration);
        return changed.IsFailure ? changed.Error : await items.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Probing of item {ItemId} skipped: {Reason}.")]
    private partial void LogSkipped(Guid itemId, string reason);
}
