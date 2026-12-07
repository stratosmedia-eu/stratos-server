// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Abstractions.Scanning;

/// <summary>
/// What is known about which title an item is, before any metadata is fetched: its kind, its name, and
/// where it sits among its parents.
/// </summary>
/// <remarks>
/// <para>
/// The resolver produces it from a path; metadata providers receive it to find the title at their service.
/// An episode is described together with its season and series through <see cref="Parent"/>:
/// <c>episode 2 → season 1 → series "Severance" (2022)</c>. The server creates or reuses the parent items
/// from that chain, so a resolver never deals with item identifiers.
/// </para>
/// <para>Two identities are equal when all their values are equal, parents included.</para>
/// </remarks>
public sealed record ItemIdentity
{
    /// <summary>The maximum length of a title, in characters.</summary>
    public const int MaxTitleLength = 500;

    /// <summary>Initializes a new instance of the <see cref="ItemIdentity"/> class.</summary>
    /// <param name="kind">What the item is. Not <see cref="ItemKind.Unknown"/>: an entry of unknown kind is not resolved at all.</param>
    /// <param name="title">The title as far as it is known, for example parsed from the file name. Surrounding white space is removed.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="kind"/> is <see cref="ItemKind.Unknown"/>, or <paramref name="title"/> is
    /// blank or longer than <see cref="MaxTitleLength"/>.
    /// </exception>
    public ItemIdentity(ItemKind kind, string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (kind == ItemKind.Unknown)
        {
            throw new ArgumentException("An item identity needs a known kind.", nameof(kind));
        }

        var trimmed = title.Trim();
        if (trimmed.Length is 0 or > MaxTitleLength)
        {
            throw new ArgumentException($"A title has 1 to {MaxTitleLength} characters.", nameof(title));
        }

        Kind = kind;
        Title = trimmed;
    }

    /// <summary>Gets what the item is.</summary>
    public ItemKind Kind { get; }

    /// <summary>Gets the title as far as it is known.</summary>
    public string Title { get; }

    /// <summary>Gets the release year, when the path or a tag gives one.</summary>
    public int? Year { get; init; }

    /// <summary>
    /// Gets the item's number among its siblings: the episode number in a season, the season number in a
    /// series, the track number on an album, the issue number in a comic series.
    /// </summary>
    public int? IndexNumber { get; init; }

    /// <summary>
    /// Gets the last number when one file holds a range (<c>S01E01-E02</c> is 1 to 2); otherwise <c>null</c>.
    /// </summary>
    public int? IndexNumberEnd { get; init; }

    /// <summary>
    /// Gets the identifiers at outside services that are already known, for example from an
    /// <c>{tmdb-438631}</c> tag in a folder name. Keys as in <see cref="ExternalIdProviders"/>.
    /// </summary>
    public ExternalIdsDto ExternalIds { get; init; } = ExternalIdsDto.Empty;

    /// <summary>Gets the item this one belongs to (the season of an episode, the series of a season), or <c>null</c> at the top.</summary>
    public ItemIdentity? Parent { get; init; }
}
