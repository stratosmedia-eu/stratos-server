// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, no paging helpers, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Querying/QueryResult.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A page of results: the items, how many exist in all, and where the page starts.</summary>
/// <typeparam name="T">The type of the items.</typeparam>
/// <param name="Items">The items of the page.</param>
/// <param name="TotalRecordCount">How many items match in all.</param>
/// <param name="StartIndex">The index of the first item of the page.</param>
internal sealed record QueryResult<T>(IReadOnlyList<T> Items, int TotalRecordCount, int StartIndex);
