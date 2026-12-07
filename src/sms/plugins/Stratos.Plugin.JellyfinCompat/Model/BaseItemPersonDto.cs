// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A person of an item as Jellyfin lists them in <c>BaseItemDto.People</c>.</summary>
/// <param name="Name">The person's name.</param>
/// <param name="Id">A stable identifier made from the person's identity at the metadata source (or the item and place).</param>
/// <param name="Role">The character of an actor.</param>
/// <param name="Type">The part: <c>Actor</c>, <c>Director</c>, or <c>Writer</c>.</param>
internal sealed record BaseItemPersonDto(string Name, Guid Id, string? Role, string Type);
