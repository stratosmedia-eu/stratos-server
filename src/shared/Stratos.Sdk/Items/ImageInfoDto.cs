// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>
/// One image of an item, with everything a client needs to reserve its space and show a placeholder
/// before the image has loaded.
/// </summary>
/// <param name="Type">The role of the image.</param>
/// <param name="Url">
/// Where to load the image: a URL reference resolved against the server's base URL. It changes when
/// the image changes, so it can be cached without revalidation.
/// </param>
/// <param name="BlurHash">The BlurHash of the image, shown as a placeholder while it loads.</param>
/// <param name="Width">The width of the original image, in pixels.</param>
/// <param name="Height">The height of the original image, in pixels.</param>
public sealed record ImageInfoDto(ImageType Type, string Url, string BlurHash, int Width, int Height)
{
    /// <summary>
    /// <c>true</c> when the item has no picture of its own and this is the server's brand placeholder for its kind (BRD-11.2).
    /// Clients may show it like any image, or draw their own default instead. It goes away when the item gets real artwork.
    /// Omitted for real images.
    /// </summary>
    public bool? Placeholder { get; init; }
}
