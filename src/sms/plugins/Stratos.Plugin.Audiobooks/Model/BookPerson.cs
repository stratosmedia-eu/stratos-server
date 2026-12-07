// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>
/// An author or narrator in one library. Not an item: a person has no file, and is linked to books with a role
/// (<see cref="BookPersonRole"/>). The same person writes some books and reads others, so there is one row for both.
/// </summary>
/// <param name="Id">The person's ID.</param>
/// <param name="LibraryId">The library the person belongs to (a library is the visibility boundary, D-13).</param>
/// <param name="Name">The name as credited.</param>
/// <param name="SortName">The name to sort by (<c>Pratchett, Terry</c>).</param>
/// <param name="IdentityKey">What makes two credits the same person (<see cref="BookText.IdentityKey"/>).</param>
/// <param name="DateAdded">When the person was first stored, in UTC.</param>
public sealed record BookPerson(Guid Id, Guid LibraryId, string Name, string SortName, string IdentityKey, DateTimeOffset DateAdded)
{
    /// <summary>Makes a person from a credited name.</summary>
    /// <param name="id">The ID for a new person.</param>
    /// <param name="libraryId">The library.</param>
    /// <param name="name">The name as credited.</param>
    /// <param name="dateAdded">When it is stored.</param>
    /// <param name="sortName">The name to sort by; the name itself when omitted.</param>
    /// <returns>The person.</returns>
    /// <exception cref="ArgumentException">Thrown when the name is empty after cleaning.</exception>
    public static BookPerson FromName(Guid id, Guid libraryId, string name, DateTimeOffset dateAdded, string? sortName = null)
    {
        var clean = BookText.Clean(name) ?? throw new ArgumentException("A person needs a name.", nameof(name));
        return new BookPerson(id, libraryId, clean, BookText.Clean(sortName) ?? clean, BookText.IdentityKey(clean)!, dateAdded);
    }
}
