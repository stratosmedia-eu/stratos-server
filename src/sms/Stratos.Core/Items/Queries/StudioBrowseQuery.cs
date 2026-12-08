// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Items.Queries;

/// <summary>Filters and pages the studios of visible video items.</summary>
public sealed record StudioBrowseQuery
{
    /// <summary>Gets the asking profile.</summary>
    public required Guid ProfileId { get; init; }

    /// <summary>Gets the library or item to look under. Null searches all visible libraries.</summary>
    public Guid? ParentId { get; init; }

    /// <summary>Gets the kinds of items to count. An empty set allows every kind.</summary>
    public IReadOnlyCollection<ItemKind> Kinds { get; init; } = [];

    /// <summary>Gets the optional case-insensitive substring to find in studio names.</summary>
    public string? SearchTerm { get; init; }

    /// <summary>Gets the number of names to skip.</summary>
    public long StartIndex { get; init; }

    /// <summary>Gets the number of names to return. Null reads every matching name.</summary>
    public int? Limit { get; init; }

    /// <summary>Gets whether to count all matching names.</summary>
    public bool IncludeTotalCount { get; init; } = true;
}

/// <summary>A studio and the number of visible items that carry it.</summary>
/// <param name="Name">The studio name.</param>
/// <param name="ItemCount">The number of visible items.</param>
public readonly record struct StudioCount(string Name, int ItemCount);
