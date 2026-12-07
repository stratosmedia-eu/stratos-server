// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>A book's place in a book series.</summary>
/// <param name="SeriesId">The series.</param>
/// <param name="Position">The position as written (<c>1</c>, <c>2.5</c>), or <c>null</c>.</param>
public sealed record BookSeriesEntry(Guid SeriesId, string? Position);
