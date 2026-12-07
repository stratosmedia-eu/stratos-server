// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Results;

namespace Stratos.Core.RatingGroups;

/// <summary>The errors of rating groups. Codes start with <c>ratingGroup.</c>.</summary>
public static class RatingGroupErrors
{
    /// <summary>Gets the error for a group name that is empty, too long, or contains control characters.</summary>
    public static Error NameInvalid { get; } = Error.Validation(
        "ratingGroup.nameInvalid",
        $"A rating group name has 1 to {RatingGroup.MaxNameLength} characters and no control characters.");

    /// <summary>Gets the error for an age cap outside the years scale.</summary>
    public static Error MaxMinAgeInvalid { get; } = Error.Validation(
        "ratingGroup.maxMinAgeInvalid",
        $"The age cap is a number of years from 0 to {ContentRating.MaxMinimumAge}, or left out for no cap.");

    /// <summary>Gets the error for an unrated policy that is neither <c>hide</c> nor <c>allow</c>.</summary>
    public static Error UnratedPolicyInvalid { get; } = Error.Validation(
        "ratingGroup.unratedPolicyInvalid",
        "The policy for unrated items is 'hide' or 'allow'.");

    /// <summary>Creates the error for a rating group that does not exist, or belongs to another account.</summary>
    /// <param name="groupId">The identifier that was asked for.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotFound(Guid groupId) => Error.NotFound(
        "ratingGroup.notFound",
        $"No rating group exists with ID '{groupId}'.");
}
