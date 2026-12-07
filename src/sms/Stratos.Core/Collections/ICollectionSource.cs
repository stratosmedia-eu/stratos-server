// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;

namespace Stratos.Core.Collections;

/// <summary>
/// Where automatic collections come from (COLL-02): a plugin that knows which titles belong together, such as the TMDb
/// collections of films. <see cref="AutomaticCollectionService"/> turns the groups into collections.
/// </summary>
public interface ICollectionSource
{
    /// <summary>Gets the kind of source, as stored in <see cref="CollectionSource.Kind"/> (<see cref="CollectionSource.TmdbCollection"/>).</summary>
    string Kind { get; }

    /// <summary>Tells whether the source has anything to say about a library.</summary>
    /// <param name="library">The library.</param>
    /// <returns><c>true</c> when it should be asked.</returns>
    bool Applies(Library library);

    /// <summary>Groups the titles of a library by the collection they belong to. Reads what the scan stored; asks nobody outside.</summary>
    /// <param name="library">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The groups.</returns>
    Task<IReadOnlyList<CollectionGroup>> ListGroupsAsync(Library library, CancellationToken cancellationToken = default);

    /// <summary>Describes a collection that does not exist here yet. May ask an outside service, so it is called only for a new collection.</summary>
    /// <param name="key">The identifier of the collection at the source.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The description, or <c>null</c> when the source cannot say now (the collection is then tried again at the next scan).</returns>
    Task<CollectionDescription?> DescribeAsync(string key, CancellationToken cancellationToken = default);
}
