// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Items.Images;

/// <summary>An image ready to be sent: its identity is known without reading any pixels.</summary>
/// <param name="ETag">The strong entity tag, with quotes, for this item version, size, and format.</param>
/// <param name="ContentType">The media type of the answer.</param>
/// <param name="LastModified">When the original last changed.</param>
/// <param name="OpenAsync">Opens the bytes: reads the original, resizes it, or takes the cached copy. Disposed by the caller.</param>
public sealed record PreparedImage(
    string ETag,
    string ContentType,
    DateTimeOffset LastModified,
    Func<CancellationToken, Task<Result<Stream>>> OpenAsync);

/// <summary>Serves the images of items (VID-04.1, 04.3). It does not decide who may see an item: callers check that first (D-13).</summary>
public interface IImageService
{
    /// <summary>Finds an image and decides what the answer will be, without reading the original.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="type">The role.</param>
    /// <param name="position">The place among the images of that role.</param>
    /// <param name="request">The wanted size.</param>
    /// <param name="acceptsWebP">Whether the client accepts <c>image/webp</c>.</param>
    /// <param name="requiredTag">When set, the image must have exactly this tag; used for requests without a sign-in.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The prepared image, or <see cref="ImageErrors.NotFound"/> (also when <paramref name="requiredTag"/> does not match).</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<PreparedImage>> PrepareAsync(
        Guid itemId,
        ImageType type,
        int position,
        ImageRequest request,
        bool acceptsWebP,
        string? requiredTag = null,
        CancellationToken cancellationToken = default);
}
