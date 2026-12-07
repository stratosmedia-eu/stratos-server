// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>One credit of a person in an item the profile may see (VID-08.2c): a line of the filmography.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Title">The item's title.</param>
/// <param name="Year">The item's year; omitted when unknown.</param>
/// <param name="Kind">The part the person has in the item.</param>
/// <param name="Role">For an actor: the character. Omitted otherwise.</param>
/// <param name="Job">For crew: the job as TMDb names it; omitted for actors.</param>
/// <param name="Department">For crew: the department; omitted when unknown.</param>
public sealed record PersonCreditDto(Guid ItemId, string Title, PersonKind Kind, int? Year = null, string? Role = null, string? Job = null, string? Department = null);
