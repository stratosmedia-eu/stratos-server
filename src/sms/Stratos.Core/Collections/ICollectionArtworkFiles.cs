// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Collections;

/// <summary>
/// Keeps the pictures people upload for collections (COLL-05): files in the server's data directory, named by the
/// collection and the content, never inside a library root. The host implements it; the domain only decides who may.
/// </summary>
public interface ICollectionArtworkFiles
{
    /// <summary>The most bytes an uploaded picture may have.</summary>
    const long MaxBytes = 10L * 1024 * 1024;

    /// <summary>Checks an uploaded picture and stores it.</summary>
    /// <param name="collectionId">The collection it is for.</param>
    /// <param name="data">The bytes of a JPEG, PNG or WebP picture; checked by their first bytes, not by what the client says.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The location of the stored file, to pass to <c>IImageIngestor</c> with <c>ImageSource.Uploaded</c>;
    /// <see cref="Items.Images.ImageErrors.TooLarge"/> over <see cref="MaxBytes"/>;
    /// <see cref="Items.Images.ImageErrors.Unreadable"/> for anything that is not one of the three formats.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<string>> SaveAsync(Guid collectionId, Stream data, CancellationToken cancellationToken = default);

    /// <summary>Deletes the stored pictures of a collection except the ones named.</summary>
    /// <param name="collectionId">The collection.</param>
    /// <param name="keep">The locations to keep (from <see cref="SaveAsync"/>); none keeps nothing.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the files are gone.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task PruneAsync(Guid collectionId, IReadOnlyCollection<string> keep, CancellationToken cancellationToken = default);
}
