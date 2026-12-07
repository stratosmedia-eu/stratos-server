// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Sdk.RatingGroups;

namespace Stratos.Core.RatingGroups;

/// <summary>
/// A rating group of an account (DECISIONS.md D-13): an age cap, a policy for unrated items, and libraries its profiles
/// never see. A profile is in at most one group; a profile in none is unrestricted inside the account's library access.
/// </summary>
public sealed record RatingGroup
{
    /// <summary>The largest number of characters in a group name.</summary>
    public const int MaxNameLength = 100;

    private RatingGroup(
        Guid id,
        Guid accountId,
        string name,
        int? maxMinAge,
        string unratedPolicy,
        IReadOnlyList<Guid> blockedLibraryIds,
        IReadOnlyList<Guid> profileIds,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        AccountId = accountId;
        Name = name;
        MaxMinAge = maxMinAge;
        UnratedPolicy = unratedPolicy;
        BlockedLibraryIds = blockedLibraryIds;
        ProfileIds = profileIds;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    /// <summary>Gets the group's identifier.</summary>
    public Guid Id { get; }

    /// <summary>Gets the account the group belongs to. A group is never visible outside it.</summary>
    public Guid AccountId { get; }

    /// <summary>Gets the display name.</summary>
    public string Name { get; }

    /// <summary>Gets the highest minimum age in years an item may have, or <c>null</c> for no cap.</summary>
    public int? MaxMinAge { get; }

    /// <summary>Gets what happens to unrated items: one of <see cref="UnratedPolicies"/>.</summary>
    public string UnratedPolicy { get; }

    /// <summary>Gets the libraries the group's profiles never see, in no particular order.</summary>
    public IReadOnlyList<Guid> BlockedLibraryIds { get; }

    /// <summary>Gets the profiles that are in the group. Kept in the profiles' own rows, so it is only filled when a group is read.</summary>
    public IReadOnlyList<Guid> ProfileIds { get; }

    /// <summary>Gets when the group was created.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Gets when the group last changed.</summary>
    public DateTimeOffset UpdatedAt { get; }

    /// <summary>Creates a rating group.</summary>
    /// <param name="id">The group's identifier.</param>
    /// <param name="accountId">The account the group belongs to.</param>
    /// <param name="name">The display name. Surrounding white space is removed.</param>
    /// <param name="maxMinAge">The highest minimum age in years (0 to <see cref="ContentRating.MaxMinimumAge"/>), or <c>null</c> for no cap.</param>
    /// <param name="unratedPolicy">One of <see cref="UnratedPolicies"/>, or <c>null</c> for <see cref="UnratedPolicies.Hide"/>.</param>
    /// <param name="blockedLibraryIds">The libraries the group's profiles never see, or <c>null</c> for none. Duplicates are dropped.</param>
    /// <param name="createdAt">When the group was created.</param>
    /// <param name="updatedAt">When the group last changed. Defaults to <paramref name="createdAt"/>.</param>
    /// <param name="profileIds">The profiles in the group, or <c>null</c> for none.</param>
    /// <returns>
    /// The group, or <see cref="RatingGroupErrors.NameInvalid"/>, <see cref="RatingGroupErrors.MaxMinAgeInvalid"/>, or
    /// <see cref="RatingGroupErrors.UnratedPolicyInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// Thrown for values only the server itself supplies: an empty identifier, or an <paramref name="updatedAt"/> earlier than <paramref name="createdAt"/>.
    /// </exception>
    public static Result<RatingGroup> Create(
        Guid id,
        Guid accountId,
        string? name,
        int? maxMinAge,
        string? unratedPolicy,
        IReadOnlyCollection<Guid>? blockedLibraryIds,
        DateTimeOffset createdAt,
        DateTimeOffset? updatedAt = null,
        IReadOnlyCollection<Guid>? profileIds = null)
    {
        DomainRules.RequireId(id, nameof(id));
        DomainRules.RequireId(accountId, nameof(accountId));
        var (created, updated) = DomainRules.NormalizeTimestamps(createdAt, updatedAt, nameof(updatedAt));

        var validName = DomainRules.NormalizeText(name, MaxNameLength);
        if (validName is null)
        {
            return RatingGroupErrors.NameInvalid;
        }

        if (maxMinAge is < 0 or > ContentRating.MaxMinimumAge)
        {
            return RatingGroupErrors.MaxMinAgeInvalid;
        }

        var policy = unratedPolicy ?? UnratedPolicies.Hide;
        if (policy is not (UnratedPolicies.Hide or UnratedPolicies.Allow))
        {
            return RatingGroupErrors.UnratedPolicyInvalid;
        }

        return new RatingGroup(
            id,
            accountId,
            validName,
            maxMinAge,
            policy,
            [.. (blockedLibraryIds ?? []).Distinct()],
            [.. (profileIds ?? []).Distinct()],
            created,
            updated);
    }

    /// <summary>Converts the group to the API contract.</summary>
    /// <returns>The group as clients see it.</returns>
    public RatingGroupDto ToDto() => new(
        Id,
        Name,
        UnratedPolicy,
        [.. BlockedLibraryIds.Order()],
        [.. ProfileIds.Order()],
        MaxMinAge);
}
