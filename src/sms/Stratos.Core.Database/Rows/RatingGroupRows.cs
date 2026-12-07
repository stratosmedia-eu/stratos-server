// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.RatingGroups;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>rating_groups</c>. See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class RatingGroupRow
{
    /// <summary>Gets or sets the group identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the identifier of the account the group belongs to.</summary>
    public Guid AccountId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the highest minimum age in years, or <c>null</c> for no cap.</summary>
    public int? MaxMinAge { get; set; }

    /// <summary>Gets or sets the policy for unrated items, <c>hide</c> or <c>allow</c>.</summary>
    public required string UnratedPolicy { get; set; }

    /// <summary>Gets or sets when the group was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when the group was last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Describes a group for a write statement.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="group"/> is <c>null</c>.</exception>
    public static RatingGroupRow From(RatingGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return new()
        {
            Id = group.Id,
            AccountId = group.AccountId,
            Name = group.Name,
            MaxMinAge = group.MaxMinAge,
            UnratedPolicy = group.UnratedPolicy,
            CreatedAt = group.CreatedAt,
            UpdatedAt = group.UpdatedAt,
        };
    }

    /// <summary>Rebuilds the group. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <param name="blockedLibraryIds">The libraries the group blocks.</param>
    /// <param name="profileIds">The profiles in the group.</param>
    /// <returns>The group.</returns>
    public RatingGroup ToEntity(IReadOnlyCollection<Guid> blockedLibraryIds, IReadOnlyCollection<Guid> profileIds) =>
        RatingGroup.Create(Id, AccountId, Name, MaxMinAge, UnratedPolicy, blockedLibraryIds, CreatedAt, UpdatedAt, profileIds).Value;
}

/// <summary>A row of <c>rating_group_libraries</c>.</summary>
public sealed class RatingGroupLibraryRow
{
    /// <summary>Gets or sets the group identifier.</summary>
    public Guid RatingGroupId { get; set; }

    /// <summary>Gets or sets the blocked library.</summary>
    public Guid LibraryId { get; set; }
}

/// <summary>The <c>id</c> and <c>rating_group_id</c> of a profile that is in a group.</summary>
public sealed class RatingGroupProfileRow
{
    /// <summary>Gets or sets the profile identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the group the profile is in.</summary>
    public Guid RatingGroupId { get; set; }
}
