// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Items.Images;

/// <summary>The expected failures of the image service.</summary>
public static class ImageErrors
{
    /// <summary>Gets the error for an item, role, or position with no image, and for an image whose original is gone.</summary>
    public static Error NotFound { get; } = Error.NotFound("image.notFound", "The item has no such image.");

    /// <summary>Gets the error for an original that is not a picture the server can read (or is too large).</summary>
    public static Error Unreadable { get; } = Error.Unprocessable("image.unreadable", "The file is not an image the server can read.");

    /// <summary>Gets the error for an uploaded picture over the size limit (10 MB).</summary>
    public static Error TooLarge { get; } = Error.Validation("image.tooLarge", "The picture is larger than 10 MB.");

    /// <summary>Gets the error for an outside image that could not be fetched.</summary>
    public static Error DownloadFailed { get; } = Error.Unexpected("image.downloadFailed", "The image could not be downloaded.");
}
