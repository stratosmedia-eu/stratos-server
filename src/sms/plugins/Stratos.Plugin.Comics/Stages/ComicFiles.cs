// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Comics.Reading;

namespace Stratos.Plugin.Comics.Stages;

/// <summary>Opens a comic's file through its root's storage provider, so comics on an SMB share read like local ones.</summary>
internal static class ComicFiles
{
    /// <summary>Opens a file and runs a reader over it.</summary>
    /// <typeparam name="T">What the reader returns.</typeparam>
    /// <param name="rootResolver">Turns the root into a storage root with its logon.</param>
    /// <param name="providers">The storage providers.</param>
    /// <param name="library">The library of the book.</param>
    /// <param name="rootId">The root of the file.</param>
    /// <param name="path">The file below the root.</param>
    /// <param name="read">Reads the open, seekable file.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>What the reader returned; the storage error (an offline share is retried); or <see cref="ComicErrors.FileUnreadable"/>.</returns>
    public static async Task<Result<T>> ReadAsync<T>(
        IStorageRootResolver rootResolver,
        IEnumerable<IStorageProvider> providers,
        Library library,
        Guid rootId,
        string path,
        Func<Stream, Result<T>> read,
        CancellationToken cancellationToken)
    {
        var root = library.Roots.FirstOrDefault(each => each.Id == rootId);
        var provider = root is null ? null : providers.FirstOrDefault(each => each.Kind == root.Kind);
        if (root is null || provider is null)
        {
            return ComicErrors.RootMissing;
        }

        var opened = await provider.OpenReadAsync(await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), path, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        await using (opened.Value.ConfigureAwait(false))
        {
            try
            {
                return read(opened.Value);
            }
            catch (IOException)
            {
                return ComicErrors.FileUnreadable;
            }
        }
    }
}
