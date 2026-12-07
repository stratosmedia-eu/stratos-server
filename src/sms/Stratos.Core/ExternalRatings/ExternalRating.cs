// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.ExternalRatings;

/// <summary>
/// One rating of an item from an outside service (VID-08.3a). It can only be made through <see cref="Create"/>, so a stored
/// rating is always inside its scale.
/// </summary>
public sealed record ExternalRating
{
    private ExternalRating(Guid itemId, ExternalRatingSource source, double value, double scale, int? voteCount)
    {
        ItemId = itemId;
        Source = source;
        Value = value;
        Scale = scale;
        VoteCount = voteCount;
    }

    /// <summary>Gets the item the rating belongs to.</summary>
    public Guid ItemId { get; }

    /// <summary>Gets the source of the rating.</summary>
    public ExternalRatingSource Source { get; }

    /// <summary>Gets the rating, from 0 up to <see cref="Scale"/>.</summary>
    public double Value { get; }

    /// <summary>Gets the top of the scale; fixed by the source.</summary>
    public double Scale { get; }

    /// <summary>Gets how many votes the rating counts, when the source says.</summary>
    public int? VoteCount { get; }

    /// <summary>Makes one validated rating. A value that fails is refused alone, so a caller can keep the others.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="source">The source.</param>
    /// <param name="value">The rating, from 0 up to <paramref name="scale"/>.</param>
    /// <param name="scale">The top of the scale; must be the one the source uses.</param>
    /// <param name="voteCount">The votes, zero or more; <c>null</c> when the source does not say.</param>
    /// <returns>The rating, or a validation error naming what is wrong.</returns>
    public static Result<ExternalRating> Create(Guid itemId, ExternalRatingSource source, double value, double scale, int? voteCount)
    {
        if (scale != ExternalRatingSources.ScaleOf(source))
        {
            return ExternalRatingErrors.ScaleInvalid;
        }

        if (!double.IsFinite(value) || value < 0 || value > scale)
        {
            return ExternalRatingErrors.ValueInvalid;
        }

        if (voteCount is < 0)
        {
            return ExternalRatingErrors.VoteCountInvalid;
        }

        return new ExternalRating(itemId, source, value, scale, voteCount);
    }
}
