// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>A book series in one library ("The Expanse"). Not an item: books are linked to it with a position.</summary>
/// <param name="Id">The series' ID.</param>
/// <param name="LibraryId">The library it belongs to.</param>
/// <param name="Name">The name.</param>
/// <param name="SortName">The name to sort by.</param>
/// <param name="IdentityKey">What makes two spellings the same series (<see cref="BookText.IdentityKey"/>).</param>
/// <param name="DateAdded">When the series was first stored, in UTC.</param>
public sealed record BookSeries(Guid Id, Guid LibraryId, string Name, string SortName, string IdentityKey, DateTimeOffset DateAdded)
{
    /// <summary>Makes a series from its name.</summary>
    /// <param name="id">The ID for a new series.</param>
    /// <param name="libraryId">The library.</param>
    /// <param name="name">The name as found.</param>
    /// <param name="dateAdded">When it is stored.</param>
    /// <param name="sortName">The name to sort by; the name itself when omitted.</param>
    /// <returns>The series.</returns>
    /// <exception cref="ArgumentException">Thrown when the name is empty after cleaning.</exception>
    public static BookSeries FromName(Guid id, Guid libraryId, string name, DateTimeOffset dateAdded, string? sortName = null)
    {
        var clean = BookText.Clean(name) ?? throw new ArgumentException("A series needs a name.", nameof(name));
        return new BookSeries(id, libraryId, clean, BookText.Clean(sortName) ?? clean, BookText.IdentityKey(clean)!, dateAdded);
    }
}
