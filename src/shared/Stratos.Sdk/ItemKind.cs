// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk;

/// <summary>
/// What a media item is inside its <see cref="MediaType"/>: a movie, a series, a season, an episode,
/// and so on.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a string key and not an enum.</b> Item kinds are defined by plugins. An enum in this
/// package would need a new SDK release for every kind a plugin adds, and an external plugin
/// (out-of-process, possibly not written in .NET) could not add one at all. A client built against
/// an older SDK would also fail to deserialize an item whose kind it does not know. A string key
/// round-trips unknown kinds unchanged, so old clients can still list such items and show a generic
/// tile.
/// </para>
/// <para>
/// <b>Key format.</b> One or more camelCase segments of ASCII letters and digits, each starting
/// with a lowercase letter, separated by dots, at most <see cref="MaxLength"/> characters:
/// <c>movie</c>, <c>podcastEpisode</c>, <c>myPlugin.lecture</c>. Keys are case-sensitive.
/// </para>
/// <para>
/// <b>Who owns which keys.</b> Single-segment keys are reserved for Stratos and its built-in
/// plugins; the ones the SDK knows are the static properties of this type. A third-party plugin
/// prefixes its kinds with its own plugin identifier (<c>myPlugin.lecture</c>) so they cannot
/// collide with a kind Stratos adds later.
/// </para>
/// <para>
/// The default value (<c>default(ItemKind)</c>) equals <see cref="Unknown"/>. Serialized to JSON as
/// the plain key string.
/// </para>
/// </remarks>
[JsonConverter(typeof(ItemKindJsonConverter))]
public readonly record struct ItemKind
{
    /// <summary>The maximum length of an item kind key, in characters.</summary>
    public const int MaxLength = 64;

    private const string UnknownKey = "unknown";

    private readonly string? _value;

    private ItemKind(string value) => _value = value;

    /// <summary>The kind is not known. This is also the default value.</summary>
    public static ItemKind Unknown { get; } = new(UnknownKey);

    /// <summary>A movie (<see cref="MediaType.Video"/>).</summary>
    public static ItemKind Movie { get; } = new("movie");

    /// <summary>A person in search results whose credits link to media items.</summary>
    public static ItemKind Person { get; } = new("person");

    /// <summary>A playable file of a film split over several files.</summary>
    public static ItemKind MoviePart { get; } = new("moviePart");

    /// <summary>A TV series; the parent of seasons (<see cref="MediaType.Video"/>).</summary>
    public static ItemKind Series { get; } = new("series");

    /// <summary>A season of a series; the parent of episodes (<see cref="MediaType.Video"/>).</summary>
    public static ItemKind Season { get; } = new("season");

    /// <summary>An episode of a series (<see cref="MediaType.Video"/>).</summary>
    public static ItemKind Episode { get; } = new("episode");

    /// <summary>An album: one release, as found in the library (<see cref="MediaType.Music"/>).</summary>
    public static ItemKind Album { get; } = new("album");

    /// <summary>A track of an album (<see cref="MediaType.Music"/>).</summary>
    public static ItemKind Track { get; } = new("track");

    /// <summary>An audiobook: one book read aloud, in one file or several (<see cref="MediaType.Audiobook"/>).</summary>
    public static ItemKind Audiobook { get; } = new("audiobook");
    /// <summary>A podcast: one show, followed through its feed (<see cref="MediaType.Podcast"/>).</summary>
    public static ItemKind Podcast { get; } = new("podcast");

    /// <summary>An episode of a podcast (<see cref="MediaType.Podcast"/>).</summary>
    public static ItemKind PodcastEpisode { get; } = new("podcastEpisode");
    /// <summary>An ebook: one EPUB or PDF file to read (<see cref="MediaType.Ebook"/>).</summary>
    public static ItemKind Book { get; } = new("book");
    /// <summary>A comic series: the issues of one series folder (<see cref="MediaType.Comic"/>).</summary>
    public static ItemKind ComicSeries { get; } = new("comicSeries");

    /// <summary>A comic issue or manga volume: one comic file (<see cref="MediaType.Comic"/>).</summary>
    public static ItemKind ComicIssue { get; } = new("comicIssue");
    /// <summary>A photo, or a video taken with a camera or phone (<see cref="MediaType.Photo"/>).</summary>
    public static ItemKind Photo { get; } = new("photo");

    /// <summary>A photo album: the photos of one folder (<see cref="MediaType.Photo"/>).</summary>
    public static ItemKind PhotoAlbum { get; } = new("photoAlbum");
    /// <summary>A home video: one of the household's own recordings in a home-video library (<see cref="MediaType.Video"/>).</summary>
    public static ItemKind HomeVideo { get; } = new("homeVideo");

    /// <summary>A folder of home videos (an event, a trip), above the videos in it (<see cref="MediaType.Video"/>).</summary>
    public static ItemKind HomeVideoFolder { get; } = new("homeVideoFolder");

    /// <summary>
    /// A collection (COLL) in a library list that shows collections instead of their titles. Its identifier is the
    /// collection's: open it with <c>GET /api/v1/collections/{id}</c>. Never the kind of a stored item.
    /// </summary>
    public static ItemKind Collection { get; } = new("collection");

    /// <summary>The key string, for example <c>episode</c>.</summary>
    public string Value => _value ?? UnknownKey;

    /// <summary>Creates an item kind from its key.</summary>
    /// <param name="value">The key, in the format described in the remarks of <see cref="ItemKind"/>.</param>
    /// <returns>The item kind with the given key.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="value"/> is not a valid key.</exception>
    public static ItemKind Create(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return TryCreate(value, out var kind)
            ? kind
            : throw new ArgumentException(
                "An item kind key is one or more camelCase ASCII segments separated by dots, "
                + $"at most {MaxLength} characters.",
                nameof(value));
    }

    /// <summary>Creates an item kind from its key, without throwing when the key is invalid.</summary>
    /// <param name="value">The key to validate.</param>
    /// <param name="kind">The item kind when the key is valid; otherwise <see cref="Unknown"/>.</param>
    /// <returns><c>true</c> when <paramref name="value"/> is a valid key; otherwise <c>false</c>.</returns>
    public static bool TryCreate([NotNullWhen(true)] string? value, out ItemKind kind)
    {
        if (IsValidKey(value))
        {
            kind = new ItemKind(value);
            return true;
        }

        kind = Unknown;
        return false;
    }

    /// <summary>Returns the key string.</summary>
    /// <returns>The same string as <see cref="Value"/>.</returns>
    public override string ToString() => Value;

    /// <summary>Compares two item kinds by key (ordinal, case-sensitive).</summary>
    /// <param name="other">The item kind to compare with.</param>
    /// <returns><c>true</c> when both have the same key; otherwise <c>false</c>.</returns>
    public bool Equals(ItemKind other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

    /// <summary>Returns the hash code of the key.</summary>
    /// <returns>An ordinal hash code of <see cref="Value"/>.</returns>
    public override int GetHashCode() => string.GetHashCode(Value, StringComparison.Ordinal);

    private static bool IsValidKey([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
        {
            return false;
        }

        var atSegmentStart = true;
        foreach (var character in value)
        {
            if (atSegmentStart)
            {
                if (!char.IsAsciiLetterLower(character))
                {
                    return false;
                }

                atSegmentStart = false;
            }
            else if (character == '.')
            {
                atSegmentStart = true;
            }
            else if (!char.IsAsciiLetterOrDigit(character))
            {
                return false;
            }
        }

        return !atSegmentStart;
    }
}
