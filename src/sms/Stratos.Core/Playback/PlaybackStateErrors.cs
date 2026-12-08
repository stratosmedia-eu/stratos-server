// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Playback;

/// <summary>The errors of playback states (progress). Codes start with <c>playbackState.</c>.</summary>
public static class PlaybackStateErrors
{
    /// <summary>Gets the error for a negative playback position.</summary>
    public static Error PositionInvalid { get; } = Error.Validation(
        "playbackState.positionInvalid",
        "A playback position cannot be negative.");

    /// <summary>Gets the error when the probe cannot determine a preceding file's running time.</summary>
    public static Error TimelineUnavailable { get; } = Error.Unprocessable(
        "playbackState.timelineUnavailable",
        "The running time of an earlier part is unavailable. Try again after the film has been probed.");

    /// <summary>Gets the error for a stored personal rating outside 0 to 100, or a rating outside 1 to 10.</summary>
    public static Error RatingInvalid { get; } = Error.Validation(
        "playbackState.ratingInvalid",
        "A rating is a whole number from 1 to 10 (stored as 0 to 100).");
}
