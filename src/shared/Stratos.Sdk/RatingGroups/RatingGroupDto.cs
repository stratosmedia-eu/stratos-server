// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.RatingGroups;

/// <summary>
/// A rating group of an account (DECISIONS.md D-13): an age cap, a policy for unrated items, and libraries its
/// profiles never see.
/// </summary>
/// <param name="Id">The group's identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="UnratedPolicy">One of <see cref="UnratedPolicies"/>.</param>
/// <param name="BlockedLibraryIds">The libraries the group's profiles never see.</param>
/// <param name="ProfileIds">The profiles of the account that are in the group.</param>
/// <param name="MaxMinAge">The highest minimum age in years an item may have; omitted for no cap.</param>
public sealed record RatingGroupDto(
    Guid Id,
    string Name,
    string UnratedPolicy,
    IReadOnlyList<Guid> BlockedLibraryIds,
    IReadOnlyList<Guid> ProfileIds,
    int? MaxMinAge = null);
