// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Core.People;

/// <summary>One credit of a person, as the filmography shows it (VID-08.2c).</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Title">The item's title.</param>
/// <param name="Year">The item's year, if known.</param>
/// <param name="Kind">The person's part in the item.</param>
/// <param name="Role">The character, for an actor.</param>
/// <param name="Job">The TMDb job, for crew.</param>
/// <param name="Department">The department, for crew.</param>
public sealed record PersonCredit(Guid ItemId, string Title, int? Year, PersonKind Kind, string? Role, string? Job, string? Department);
