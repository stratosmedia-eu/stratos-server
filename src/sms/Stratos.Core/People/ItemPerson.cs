// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Core.People;

/// <summary>A person stored for an item (VID-07): where the credits came from, and where the picture is.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Ordinal">The place among all people of the item, from 0: actors in billing order, then directors, then writers.</param>
/// <param name="Kind">The part.</param>
/// <param name="Name">The name.</param>
/// <param name="Role">The character or credit, if known.</param>
/// <param name="SourceId">The person's identifier at the source (TMDb), if known.</param>
/// <param name="ImageUrl">The https address of the picture at the source, if any. Never sent to clients: the server serves the picture.</param>
/// <param name="Job">The crew job as TMDb names it, if known (VID-08.2b).</param>
/// <param name="Department">The crew department, if known.</param>
public sealed record ItemPerson(Guid ItemId, int Ordinal, PersonKind Kind, string Name, string? Role, long? SourceId, string? ImageUrl, string? Job = null, string? Department = null)
{
    /// <summary>Gets the stored person identifier when the credit has a person record.</summary>
    public Guid? PersonId { get; init; }
}
