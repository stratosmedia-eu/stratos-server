// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections;
using Stratos.Core.Libraries;
using Stratos.Plugin.Comics.Data;
using Stratos.Sdk;

namespace Stratos.Plugin.Comics.Collections;

/// <summary>Groups comic issues by one cleaned ComicInfo field for automatic collections (COLL-02.2).</summary>
/// <param name="store">Reads the stored comic metadata.</param>
/// <param name="kind">The ComicInfo field represented by this source.</param>
internal sealed class ComicCollectionSource(IComicStore store, string kind) : ICollectionSource
{
    /// <inheritdoc/>
    public string Kind => kind;

    /// <inheritdoc/>
    public bool Applies(Library library)
    {
        ArgumentNullException.ThrowIfNull(library);
        return library.MediaType == MediaType.Comic;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<CollectionGroup>> ListGroupsAsync(Library library, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        return store.ListCollectionGroupsAsync(library.Id, kind, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<CollectionDescription?> DescribeAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<CollectionDescription?>(new CollectionDescription(key, null, null, null));
    }
}
