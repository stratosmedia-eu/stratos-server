// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.RatingGroups;

/// <summary>
/// The values of a rating group's <c>unratedPolicy</c>: what happens to an item that has no age rating (DECISIONS.md D-13).
/// </summary>
public static class UnratedPolicies
{
    /// <summary>Gets the policy that hides unrated items from the group's profiles. The default.</summary>
    public const string Hide = "hide";

    /// <summary>Gets the policy that shows unrated items to the group's profiles.</summary>
    public const string Allow = "allow";
}
