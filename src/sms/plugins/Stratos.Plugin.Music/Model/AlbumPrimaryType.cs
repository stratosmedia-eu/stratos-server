// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>
/// The primary types of an album as MusicBrainz defines them (<c>RELEASETYPE</c> tag), in their stored lower-case form.
/// </summary>
/// <remarks>
/// Text, not an enum: the names are MusicBrainz's, and one of them is <c>single</c>. Secondary types such as live or
/// soundtrack are not modelled, except compilation, which is <see cref="AlbumDetails.IsCompilation"/> because it changes
/// how tracks are grouped.
/// </remarks>
public static class AlbumPrimaryType
{
    /// <summary>A full-length album.</summary>
    public const string Album = "album";

    /// <summary>A single (<c>single</c>; the constant is not called <c>Single</c>, which is a type name).</summary>
    public const string SingleRelease = "single";

    /// <summary>An extended play.</summary>
    public const string Ep = "ep";

    /// <summary>A broadcast (a radio show released as music).</summary>
    public const string Broadcast = "broadcast";

    /// <summary>Anything else.</summary>
    public const string Other = "other";

    /// <summary>Gets every primary type.</summary>
    public static IReadOnlyList<string> All { get; } = [Album, SingleRelease, Ep, Broadcast, Other];

    /// <summary>Checks a primary type.</summary>
    /// <param name="value">The value, in its stored form.</param>
    /// <returns><c>true</c> when it is one of <see cref="All"/>.</returns>
    public static bool IsKnown(string? value) => value is not null && All.Contains(value, StringComparer.Ordinal);
}
