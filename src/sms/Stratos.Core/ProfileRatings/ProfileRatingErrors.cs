// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.ProfileRatings;

/// <summary>The validation errors of profile ratings (VID-08.5a).</summary>
public static class ProfileRatingErrors
{
    /// <summary>The stars are not a half step between 0.5 and 5.0.</summary>
    public static Error StarsInvalid { get; } = Error.Validation(
        "profileRating.starsInvalid",
        "A rating is 0.5 to 5.0 stars in half steps.");
}
