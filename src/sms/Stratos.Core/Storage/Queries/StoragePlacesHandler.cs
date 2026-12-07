// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Libraries.Queries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Storage.Queries;

/// <summary>Lists every storage place with the health of the library roots in it (LIB-10). Read only.</summary>
/// <param name="libraries">Lists the libraries and their roots.</param>
/// <param name="spaces">The space readers, one per kind of storage.</param>
/// <param name="roots">Loads a root with its logon reference.</param>
/// <param name="resolver">Turns a root into a storage root with its saved logon.</param>
public sealed class StoragePlacesHandler(ILibraryQueries libraries, IEnumerable<IStorageSpaceProvider> spaces, ILibraryRepository roots, IStorageRootResolver resolver)
{
    /// <summary>Lists the places, ordered by kind and location; roots in the same place are grouped together.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The places. A root whose space cannot be read has no free or total bytes; it is never left out.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<IReadOnlyList<StoragePlaceDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        var rows = new List<(StorageKind Kind, string Location, StorageRootHealthDto Root)>();
        foreach (var library in await libraries.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            foreach (var root in library.Roots ?? [])
            {
                if (root.Id is not { } rootId)
                {
                    continue;
                }

                var (free, total) = await SpaceOfAsync(root, cancellationToken).ConfigureAwait(false);
                rows.Add((root.Kind, root.Location, new StorageRootHealthDto(library.Id, library.Name, rootId, root.OfflineSince is null, root.OfflineSince, root.LastScanAt, free, total)));
            }
        }

        return [.. rows
            .GroupBy(row => (row.Kind, row.Location))
            .OrderBy(group => group.Key.Kind)
            .ThenBy(group => group.Key.Location, StringComparer.Ordinal)
            .Select(group => new StoragePlaceDto(group.Key.Kind, group.Key.Location, [.. group.Select(row => row.Root)]))];
    }

    private async Task<(long? Free, long? Total)> SpaceOfAsync(LibraryRootDto root, CancellationToken cancellationToken)
    {
        var provider = spaces.FirstOrDefault(candidate => candidate.Kind == root.Kind);
        if (provider is null)
        {
            return (null, null);
        }

        var stored = root.Id is { } id ? await roots.GetRootAsync(id, cancellationToken).ConfigureAwait(false) : null;
        var storage = stored is null ? new StorageRoot(root.Kind, root.Location) : await resolver.ResolveAsync(stored, cancellationToken).ConfigureAwait(false);
        var result = await provider.GetSpaceAsync(storage, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? (result.Value.FreeBytes, result.Value.TotalBytes) : (null, null);
    }
}
