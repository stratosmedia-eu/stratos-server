// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Libraries;

/// <summary>
/// Loads and saves <see cref="Library"/> aggregates (a library with its roots). Write side only:
/// lists for screens come from <see cref="Queries.ILibraryQueries"/>.
/// </summary>
public interface ILibraryRepository
{
    /// <summary>Loads one library with its roots.</summary>
    /// <param name="id">The identifier of the library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The library, or <c>null</c> when none has this identifier.</returns>
    Task<Library?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads one root by its identifier, with the reference of its stored logon.</summary>
    /// <param name="rootId">The identifier of the root.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The root, or <c>null</c> when none has this identifier.</returns>
    Task<LibraryRoot?> GetRootAsync(Guid rootId, CancellationToken cancellationToken = default);

    /// <summary>Loads every library with its roots, for commands that work on all of them (scheduled scans).</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>All libraries, ordered by name.</returns>
    Task<IReadOnlyList<Library>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Stores a new library and its roots.</summary>
    /// <param name="library">The library to store.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="LibraryErrors.NameTaken"/>.</returns>
    Task<Result> AddAsync(Library library, CancellationToken cancellationToken = default);

    /// <summary>Replaces a stored library and its roots with the given state.</summary>
    /// <param name="library">The new state. Its identifier selects the library to replace.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="LibraryErrors.NotFound"/> or <see cref="LibraryErrors.NameTaken"/>.</returns>
    Task<Result> UpdateAsync(Library library, CancellationToken cancellationToken = default);

    /// <summary>Deletes a library, its roots, and everything that belongs to it.</summary>
    /// <param name="id">The identifier of the library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when a library was deleted; <c>false</c> when none had this identifier.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Counts the items stored for some roots of a library: what removing those roots would delete.</summary>
    /// <param name="libraryId">The identifier of the library.</param>
    /// <param name="rootIds">The identifiers of the roots.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The number of items that belong to the library and to one of the roots.</returns>
    Task<long> CountItemsInRootsAsync(Guid libraryId, IReadOnlyCollection<Guid> rootIds, CancellationToken cancellationToken = default);
}
