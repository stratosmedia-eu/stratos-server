// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items;

/// <summary>
/// Keeps the video bitrates the server measured itself because the probe could not tell them (ENG-04): one outcome per item,
/// for one version of its file.
/// </summary>
/// <remarks>
/// A measured rate is written into the item's video stream and survives a new probe of the same file
/// (<see cref="IMediaItemRepository.ReplaceStreamsAsync"/> puts it back into a stream that again states none). A rate the
/// probe states always wins, and a changed file is measured anew.
/// </remarks>
public interface IVideoBitrateStore
{
    /// <summary>Gets the version of an item's file when it still waits for a measurement.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The version of the file, or <c>null</c> when this version was already measured (with or without a result), the scan knows
    /// no file for the item, or the file is missing.
    /// </returns>
    Task<VideoFileVersion?> GetUnmeasuredVersionAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records how the measurement of one version ended and writes a measured rate into the stream, unless that stream states
    /// one. Nothing is stored when the file has changed since, or the item is gone.
    /// </summary>
    /// <param name="itemId">The item.</param>
    /// <param name="streamIndex">The index of the measured video stream.</param>
    /// <param name="version">The version of the file that was measured.</param>
    /// <param name="bitrate">The rate in bits per second, or <c>null</c> when the file could not be measured.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is stored.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="streamIndex"/> is negative or <paramref name="bitrate"/> is not positive.</exception>
    Task SaveAsync(Guid itemId, int streamIndex, VideoFileVersion version, long? bitrate, CancellationToken cancellationToken = default);
}
