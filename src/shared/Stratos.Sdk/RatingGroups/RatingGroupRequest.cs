// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.RatingGroups;

/// <summary>
/// A rating group as an account admin sets it: every value is replaced. Body of
/// <c>POST /api/v1/accounts/me/rating-groups</c> and <c>PUT /api/v1/accounts/me/rating-groups/{groupId}</c>.
/// </summary>
/// <param name="Name">The display name, 1 to 100 characters.</param>
/// <param name="MaxMinAge">
/// The highest minimum age an item may have, in years (0 to 21, the scale of an item's normalized rating);
/// omitted for no cap.
/// </param>
/// <param name="UnratedPolicy">One of <see cref="UnratedPolicies"/>; omitted means <see cref="UnratedPolicies.Hide"/>.</param>
/// <param name="BlockedLibraryIds">Libraries the group's profiles never see; omitted means none.</param>
public sealed record RatingGroupRequest(
    string Name,
    int? MaxMinAge = null,
    string? UnratedPolicy = null,
    IReadOnlyList<Guid>? BlockedLibraryIds = null);
