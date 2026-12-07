// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>An item or library in an item's ancestor chain, ordered from the nearest parent to the library.</summary>
/// <param name="Id">The ancestor's identifier.</param>
/// <param name="Title">The item's title or the library's name.</param>
/// <param name="MediaType">The ancestor's media type.</param>
/// <param name="Kind">The item kind, omitted for a library.</param>
public sealed record ItemAncestorDto(Guid Id, string Title, MediaType MediaType, string? Kind = null);
