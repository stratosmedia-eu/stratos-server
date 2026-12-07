// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Ebooks.Model;

/// <summary>
/// An author or a book series in one library: not an item, linked to books. Both have the same shape, so one type serves
/// them; which table it is in says which it is.
/// </summary>
/// <param name="Id">The ID.</param>
/// <param name="LibraryId">The library it belongs to (a library is the visibility boundary, D-13).</param>
/// <param name="Name">The name as credited.</param>
/// <param name="SortName">The name to sort by (<c>Pratchett, Terry</c>).</param>
/// <param name="IdentityKey">What makes two spellings the same (<see cref="BookText.IdentityKey"/>).</param>
/// <param name="DateAdded">When it was first stored, in UTC.</param>
public sealed record NamedEntry(Guid Id, Guid LibraryId, string Name, string SortName, string IdentityKey, DateTimeOffset DateAdded)
{
    /// <summary>Makes an entry from a name.</summary>
    /// <param name="id">The ID for a new entry.</param>
    /// <param name="libraryId">The library.</param>
    /// <param name="name">The name as found.</param>
    /// <param name="dateAdded">When it is stored.</param>
    /// <param name="sortName">The name to sort by; the name itself when omitted.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentException">Thrown when the name is empty after cleaning.</exception>
    public static NamedEntry FromName(Guid id, Guid libraryId, string name, DateTimeOffset dateAdded, string? sortName = null)
    {
        var clean = BookText.Clean(name) ?? throw new ArgumentException("An author or series needs a name.", nameof(name));
        return new NamedEntry(id, libraryId, clean, BookText.Clean(sortName) ?? clean, BookText.IdentityKey(clean)!, dateAdded);
    }
}
