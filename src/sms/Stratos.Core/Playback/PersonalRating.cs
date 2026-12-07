// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Playback;

/// <summary>
/// The scale of a profile's personal rating (OREQ-10, owner 2026-10-22): the apps show whole numbers from 1 to 10, the
/// database stores 0 to 100 (<c>playback_states.personal_rating</c>) so another scale can be mapped onto it later. No half stars.
/// </summary>
public static class PersonalRating
{
    /// <summary>The factor between the apps' scale and the stored one.</summary>
    public const int StoredPerStep = 10;

    /// <summary>Converts a rating from the apps' 1 to 10 scale to the stored 10 to 100.</summary>
    /// <param name="rating">The rating, 1 to 10.</param>
    /// <returns>The stored value, or <see cref="PlaybackStateErrors.RatingInvalid"/> when the rating is outside 1 to 10.</returns>
    public static Result<int> ToStored(int rating) =>
        rating is >= 1 and <= 10 ? Result.Success(rating * StoredPerStep) : PlaybackStateErrors.RatingInvalid;

    /// <summary>Converts a stored 0 to 100 value to the apps' 1 to 10 scale, rounding half up; a stored 0 to 4 reads as 1.</summary>
    /// <param name="stored">The stored value.</param>
    /// <returns>The rating, or <see cref="PlaybackStateErrors.RatingInvalid"/> when the value is outside 0 to 100.</returns>
    public static Result<int> FromStored(int stored) =>
        stored is >= 0 and <= 100 ? Result.Success(Math.Clamp((stored + (StoredPerStep / 2)) / StoredPerStep, 1, 10)) : PlaybackStateErrors.RatingInvalid;
}
