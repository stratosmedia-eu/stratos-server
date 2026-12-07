// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Items.Images;

/// <summary>
/// The brand placeholder pictures (BRD-11.2), named by <see cref="ItemPlaceholders"/>, at the asked size.
/// </summary>
public interface IPlaceholderImages
{
    /// <summary>Prepares a placeholder picture at the asked size.</summary>
    /// <param name="name">The picture name.</param>
    /// <param name="request">The wanted size.</param>
    /// <param name="acceptsWebP">Whether the client accepts <c>image/webp</c>.</param>
    /// <returns>The prepared picture, or <see cref="ImageErrors.NotFound"/> for an unknown name.</returns>
    Result<PreparedImage> Prepare(string name, ImageRequest request, bool acceptsWebP);
}
