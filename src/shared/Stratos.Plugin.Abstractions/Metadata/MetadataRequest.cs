// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;

namespace Stratos.Plugin.Abstractions.Metadata;

/// <summary>A question to a metadata provider or enricher: "what do you know about this item?"</summary>
/// <param name="Item">Which title is meant, with its parents and every identifier known so far.</param>
public sealed record MetadataRequest(ItemIdentity Item)
{
    /// <summary>The language used when the server has no preference configured.</summary>
    public const string DefaultLanguage = "en";

    /// <summary>
    /// Gets the preferred language of titles and descriptions, as an IETF BCP 47 tag (<c>en</c>, <c>hr</c>,
    /// <c>pt-BR</c>). A provider that has nothing in this language answers in the title's original language.
    /// </summary>
    public string Language { get; init; } = DefaultLanguage;

    /// <summary>
    /// Gets the identifier of the library root that holds the item's file, or <c>null</c> for an item
    /// without a file of its own (a series, a season).
    /// </summary>
    public Guid? RootId { get; init; }

    /// <summary>
    /// Gets the path of the item's file or folder relative to <see cref="RootId"/>, with <c>/</c> between
    /// segments, or <c>null</c> for an item without one. For providers that read what lies next to the
    /// file (an <c>.nfo</c>, a <c>poster.jpg</c>) through the server's storage access.
    /// </summary>
    public string? Path { get; init; }
}
