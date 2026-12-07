// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Collections;

/// <summary>The titles of one library that a source puts in one automatic collection.</summary>
/// <param name="Key">The identifier of the collection at the source (<see cref="CollectionSource.Key"/>).</param>
/// <param name="ItemIds">The titles, in no particular order.</param>
public sealed record CollectionGroup(string Key, IReadOnlyList<Guid> ItemIds);

/// <summary>What a source says about a collection it has not met before.</summary>
/// <param name="Name">The name, for example "Minions Collection".</param>
/// <param name="Overview">The description, or <c>null</c>.</param>
/// <param name="PosterUrl">An https address of the poster, or <c>null</c>.</param>
/// <param name="BackdropUrl">An https address of the backdrop, or <c>null</c>.</param>
public sealed record CollectionDescription(string Name, string? Overview, string? PosterUrl, string? BackdropUrl);
