// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Stratos.Plugin.Music.Model;
using Stratos.Plugin.Music.Tags;

namespace Stratos.Plugin.Music.Grouping;

/// <summary>
/// Decides which album a track belongs to (MUS-02.2), from its tags first and its folders when the tags are silent.
/// </summary>
/// <remarks>
/// <para>The grouping key, in order of trust:</para>
/// <list type="number">
/// <item><c>release:</c> the MusicBrainz release ID. Tracks of one release are one album wherever they lie (CD1 and CD2 in
/// sibling folders).</item>
/// <item><c>compilation:</c> a compilation (<c>COMPILATION=1</c>, or the album artist "Various Artists"): the album title and
/// the album folder. Track artists differ, and the album artist is often missing on some tracks, so it is not used.</item>
/// <item><c>album:</c> the album artist, the album title, and the album folder. The folder keeps apart two albums of one
/// title by one artist (Weezer's self-titled albums) and the loose tracks of different folders.</item>
/// </list>
/// <para>The key is hashed (SHA-256, the first 32 hex digits) so a deep folder never makes it too long for an index.</para>
/// </remarks>
public static class AlbumGrouping
{
    private static readonly string[] _variousArtists = ["various artists", "various", "va", "v.a.", "verschiedene interpreten", "razni izvođači"];

    /// <summary>Decides the album of a track.</summary>
    /// <param name="rootId">The track's library root (part of the key: two roots may have the same folder).</param>
    /// <param name="trackPath">The track's path below the root.</param>
    /// <param name="tags">The track's tags.</param>
    /// <returns>The album.</returns>
    public static AlbumIdentity Decide(Guid rootId, string trackPath, AudioTags tags)
    {
        ArgumentNullException.ThrowIfNull(trackPath);
        ArgumentNullException.ThrowIfNull(tags);
        var folder = AlbumFolder.Parse(trackPath);
        var title = tags.Album ?? folder.Title ?? AlbumIdentity.UnknownAlbum;
        var credit = tags.AlbumArtist ?? (tags.AlbumArtists.Count > 0 ? string.Join(", ", tags.AlbumArtists) : null);
        var isCompilation = tags.IsCompilation || (credit is not null && IsVariousArtists(credit));
        var year = tags.ReleaseDate is { } date ? int.Parse(date.AsSpan(0, 4), System.Globalization.CultureInfo.InvariantCulture) : folder.Year;

        IReadOnlyList<ArtistCredit> artists;
        if (isCompilation)
        {
            credit = credit is not null && !IsVariousArtists(credit) ? credit : AlbumIdentity.VariousArtists;
            artists = [];
        }
        else
        {
            // The album artists, else the track's artists, else the folders; else nobody, filed as "Unknown Artist".
            artists = Credits(tags.AlbumArtists, tags.AlbumArtistsSort, tags.AlbumArtistIds);
            if (artists.Count == 0 && credit is null)
            {
                artists = Credits(tags.Artists, tags.ArtistsSort, tags.ArtistIds);
                credit = tags.Artist;
            }

            if (artists.Count == 0 && credit is null && folder.Artist is { } folderArtist)
            {
                artists = [new ArtistCredit(folderArtist)];
                credit = folderArtist;
            }

            if (artists.Count == 0 && credit is not null)
            {
                artists = [new ArtistCredit(credit)];
            }

            credit ??= AlbumIdentity.UnknownArtist;
        }

        var key = tags.ReleaseId is { } release
            ? $"release:{release:D}"
            : isCompilation
                ? Hashed("compilation", MusicText.Fold(title), rootId.ToString("D"), folder.Path)
                : Hashed("album", MusicText.Fold(credit), MusicText.Fold(title), rootId.ToString("D"), folder.Path);
        return new AlbumIdentity(key, title, credit, artists, isCompilation, tags.DiscNumber ?? folder.DiscNumber ?? 1)
        {
            Year = year,
            ReleaseDate = tags.ReleaseDate,
            OriginalYear = tags.OriginalYear,
            PrimaryType = tags.ReleaseType,
            ReleaseId = tags.ReleaseId,
            ReleaseGroupId = tags.ReleaseGroupId,
            DiscSubtitle = tags.DiscSubtitle,
        };
    }

    /// <summary>Pairs names with their sort names and MusicBrainz IDs, by position (only when the lists line up).</summary>
    /// <param name="names">The names.</param>
    /// <param name="sortNames">The sort names, by position.</param>
    /// <param name="ids">The MusicBrainz IDs, by position.</param>
    /// <returns>The credits.</returns>
    public static IReadOnlyList<ArtistCredit> Credits(IReadOnlyList<string> names, IReadOnlyList<string> sortNames, IReadOnlyList<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(sortNames);
        ArgumentNullException.ThrowIfNull(ids);
        var sorted = sortNames.Count == names.Count;
        var identified = ids.Count == names.Count;
        return [.. names.Select((name, index) => new ArtistCredit(name, sorted ? sortNames[index] : null, identified ? ids[index] : null))];
    }

    private static bool IsVariousArtists(string credit) => _variousArtists.Contains(MusicText.Fold(credit), StringComparer.Ordinal);

    private static string Hashed(string kind, params string?[] parts)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', parts.Select(part => part ?? string.Empty))));
        return $"{kind}:{Convert.ToHexStringLower(hash)[..32]}";
    }
}
