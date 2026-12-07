// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.ExternalRatings;

/// <summary>The validation errors of external ratings (VID-08.3a).</summary>
public static class ExternalRatingErrors
{
    /// <summary>A rating value is not a number from 0 up to its scale.</summary>
    public static Error ValueInvalid { get; } = Error.Validation(
        "externalRating.valueInvalid",
        "A rating value is a number from 0 up to the top of its scale.");

    /// <summary>A rating's scale is not the one its source uses.</summary>
    public static Error ScaleInvalid { get; } = Error.Validation(
        "externalRating.scaleInvalid",
        "A rating's scale is 10 for TMDb and IMDb, and 100 for Rotten Tomatoes and Metacritic.");

    /// <summary>A vote count is negative.</summary>
    public static Error VoteCountInvalid { get; } = Error.Validation(
        "externalRating.voteCountInvalid",
        "A vote count is zero or more.");
}
