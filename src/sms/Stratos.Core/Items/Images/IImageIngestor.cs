// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Items.Images;

/// <summary>Reads an original once and makes the record for it: size, BlurHash, tag (VID-04.2).</summary>
public interface IImageIngestor
{
    /// <summary>Reads an image from a library root or downloads it, and describes it.</summary>
    /// <param name="itemId">The item the image is for.</param>
    /// <param name="type">The role.</param>
    /// <param name="position">The place among the images of that role.</param>
    /// <param name="source">Where the original is.</param>
    /// <param name="rootId">The library root of a local original; <c>null</c> for a download.</param>
    /// <param name="location">The path below the root, or the https URL.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The record; <see cref="ImageErrors.Unreadable"/> for something that is not a picture;
    /// <see cref="ImageErrors.NotFound"/> for a missing file; <see cref="ImageErrors.DownloadFailed"/>; or the storage error
    /// when a share cannot be reached (the scan retries those).
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<ItemImage>> IngestAsync(
        Guid itemId,
        ImageType type,
        int position,
        ImageSource source,
        Guid? rootId,
        string location,
        CancellationToken cancellationToken = default);
}
