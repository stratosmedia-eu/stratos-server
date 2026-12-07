// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Libraries;

namespace Stratos.Core.Libraries.Queries;

/// <summary>
/// The read side of libraries: returns the API's read models directly, without loading
/// <see cref="Library"/> entities (code-style.md, light CQRS).
/// </summary>
public interface ILibraryQueries
{
    /// <summary>Lists every library on the server.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>All libraries, ordered by name.</returns>
    Task<IReadOnlyList<LibraryDto>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets one library with its roots.</summary>
    /// <param name="id">The identifier of the library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The library, or <c>null</c> when none has this identifier.</returns>
    Task<LibraryDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Lists the libraries a profile may see (the visibility filter, D-13), without their roots.</summary>
    /// <param name="profileId">The identifier of the profile that is asking.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The visible libraries, ordered by name. Their <c>Roots</c> are <c>null</c>: server paths are for admins.</returns>
    Task<IReadOnlyList<LibraryDto>> ListVisibleAsync(Guid profileId, CancellationToken cancellationToken = default);
}
