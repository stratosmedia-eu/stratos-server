// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Subtitles;

/// <summary>
/// Delivers one subtitle track of an item as a text file in the format a client asks for (SUB-02): an embedded track is
/// extracted from the video, an external one is read from its file, decoded to UTF-8, and converted. Results are cached.
/// </summary>
/// <remarks>
/// The service does not check who may see the item; the endpoint does that first (the visibility filter, D-13).
/// </remarks>
public interface ISubtitleService
{
    /// <summary>Gets a subtitle track.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="streamIndex">The index of the track in the item's track list (<c>MediaStreamDto.Index</c>; external subtitles follow the embedded streams).</param>
    /// <param name="format">The format to deliver. ASS is delivered unchanged from an ASS track, and converted from other text tracks only when FFmpeg can.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The file, or <see cref="SubtitleErrors.NotFound(int)"/>, <see cref="SubtitleErrors.NeedsBurnIn"/> for a picture subtitle,
    /// <see cref="SubtitleErrors.ConversionFailed"/>, or the storage error when the share cannot be reached.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<SubtitleFile>> GetAsync(Guid itemId, int streamIndex, SubtitleFormat format, CancellationToken cancellationToken = default);
}

/// <summary>A subtitle track in a delivered format.</summary>
/// <param name="Content">The file, UTF-8 without a byte order mark.</param>
/// <param name="Format">The format of <paramref name="Content"/>.</param>
public sealed record SubtitleFile(byte[] Content, SubtitleFormat Format);
