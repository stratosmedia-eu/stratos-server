// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;

namespace Stratos.Core.Collections;

/// <summary>The URL a client fetches a collection's own picture from: the one place that spells it.</summary>
public static class CollectionImageUrl
{
    /// <summary>Gets the URL of a collection's picture.</summary>
    /// <param name="collectionId">The collection.</param>
    /// <param name="tag">The picture's tag, which changes when the picture changes.</param>
    /// <returns>A path on this server, with the tag as its query.</returns>
    public static string For(Guid collectionId, string tag) =>
        string.Create(CultureInfo.InvariantCulture, $"/api/v1/collections/{collectionId}/image?tag={tag}");
}
