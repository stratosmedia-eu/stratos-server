// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Plugin.Music.Model;
using Stratos.Plugin.Music.Scanning;

namespace Stratos.Plugin.Music.Tags;

/// <summary>
/// Reads tags with TagLib# (LGPL-2.1-only, MUS-02). The common fields come from TagLib#'s merged tag; the fields it has
/// no property for (compilation, full dates, work and movement, lyricist, disc subtitle) are read per format under the
/// names MusicBrainz Picard writes.
/// </summary>
internal sealed class TagLibTagReader : ITagReader
{
    /// <inheritdoc/>
    public async Task<AudioTags> ReadAsync(Stream file, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(path);
        if (AudioFileTypes.GetMimeType(path) is not { } mimeType)
        {
            return AudioTags.Empty;
        }

        // TagLib# reads synchronously; a network share must not block a thread of the pool while it does.
        return await Task.Run(() => Read(file, path, mimeType), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens a file with TagLib#, or <c>null</c> when it is not a file of its format.</summary>
    /// <param name="file">The open stream.</param>
    /// <param name="path">The file's path.</param>
    /// <param name="mimeType">The format (<see cref="AudioFileTypes.GetMimeType"/>).</param>
    /// <returns>The opened file, or <c>null</c>.</returns>
    /// <exception cref="IOException">Thrown when the stream fails.</exception>
    internal static TagLib.File? Open(Stream file, string path, string mimeType)
    {
        try
        {
            return TagLib.File.Create(new StreamFileAbstraction(Path.GetFileName(path), file), mimeType, TagLib.ReadStyle.None);
        }
        catch (TagLib.CorruptFileException)
        {
            return null;
        }
        catch (TagLib.UnsupportedFormatException)
        {
            return null;
        }
    }

    private static AudioTags Read(Stream stream, string path, string mimeType)
    {
        using var file = Open(stream, path, mimeType);
        if (file is null)
        {
            return AudioTags.Empty;
        }

        var tag = file.Tag;
        var fields = new TagFields(file);
        var artists = Values(fields.All("ARTISTS") is { Count: > 0 } multi ? multi : tag.Performers);
        var albumArtists = Values(fields.All("ALBUMARTISTS") is { Count: > 0 } albumMulti ? albumMulti : tag.AlbumArtists);
        var (movementNumber, movementCount) = ReadMovement(fields);
        var releaseDate = ReadDate(fields.First("DATE")) ?? (tag.Year is >= 1 and <= 9999 ? tag.Year.ToString("D4", CultureInfo.InvariantCulture) : null);
        return new AudioTags
        {
            Title = MusicText.Clean(tag.Title),
            Album = MusicText.Clean(tag.Album),
            AlbumArtist = MusicText.Clean(fields.First("ALBUMARTIST")) ?? (albumArtists.Length > 0 ? string.Join(", ", albumArtists) : null),
            AlbumArtists = albumArtists,
            AlbumArtistsSort = Values(tag.AlbumArtistsSort),
            AlbumArtistIds = Ids(tag.MusicBrainzReleaseArtistId),
            Artist = MusicText.Clean(fields.First("ARTIST")) ?? (artists.Length > 0 ? string.Join(", ", artists) : null),
            Artists = artists,
            ArtistsSort = Values(tag.PerformersSort),
            ArtistIds = Ids(tag.MusicBrainzArtistId),
            Composers = Values(tag.Composers),
            Conductors = Values(fields.All("CONDUCTOR") is { Count: > 0 } conductors ? conductors : [tag.Conductor]),
            Lyricists = Values(fields.All("LYRICIST")),
            Arrangers = Values(fields.All("ARRANGER")),
            Remixers = Values(fields.All("REMIXER") is { Count: > 0 } remixers ? remixers : [tag.RemixedBy]),
            Genres = Values(tag.Genres),
            TrackNumber = tag.Track is >= 1 and <= 9999 ? (int)tag.Track : null,
            DiscNumber = tag.Disc is >= 1 and <= 999 ? (int)tag.Disc : null,
            DiscSubtitle = MusicText.Clean(fields.First("DISCSUBTITLE")),
            ReleaseDate = releaseDate,
            OriginalYear = ReadDate(fields.First("ORIGINALDATE") ?? fields.First("ORIGINALYEAR")) is { } original ? int.Parse(original.AsSpan(0, 4), CultureInfo.InvariantCulture) : null,
            IsCompilation = fields.IsCompilation(),
            ReleaseType = ReadReleaseType(tag.MusicBrainzReleaseType),
            ReleaseId = Ids(tag.MusicBrainzReleaseId).FirstOrDefault() is { } release && release != Guid.Empty ? release : null,
            ReleaseGroupId = Ids(tag.MusicBrainzReleaseGroupId).FirstOrDefault() is { } group && group != Guid.Empty ? group : null,
            RecordingId = Ids(tag.MusicBrainzTrackId).FirstOrDefault() is { } recording && recording != Guid.Empty ? recording : null,
            ReleaseTrackId = Ids(fields.First("MUSICBRAINZ_RELEASETRACKID")).FirstOrDefault() is { } releaseTrack && releaseTrack != Guid.Empty ? releaseTrack : null,
            Isrc = ReadIsrc(tag.ISRC ?? fields.First("ISRC")),
            Work = MusicText.Clean(fields.First("WORK")),
            MovementName = MusicText.Clean(fields.First("MOVEMENTNAME")),
            MovementNumber = movementNumber,
            MovementCount = movementCount,
            Lyrics = string.IsNullOrWhiteSpace(tag.Lyrics) ? null : tag.Lyrics.Trim(),
            HasPicture = tag.Pictures.Length > 0,
        };
    }

    // Cleaned, non-empty, without repeats (case kept, compared without it).
    private static string[] Values(IEnumerable<string?>? values) =>
        values is null ? [] : [.. values.Select(MusicText.Clean).OfType<string>().DistinctBy(value => value.ToLowerInvariant())];

    // MusicBrainz IDs, several of which TagLib# joins with '/' (and some taggers with ';').
    private static Guid[] Ids(string? joined) =>
        joined is null ? [] : [.. joined.Split(['/', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(text => Guid.TryParse(text, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)];

    // "1973", "1973-03", "1973-03-01", "1973-03-01T12:00:00"; anything else is dropped.
    private static string? ReadDate(string? value)
    {
        var text = MusicText.Clean(value);
        if (text is null)
        {
            return null;
        }

        foreach (var length in new[] { 10, 7, 4 })
        {
            if (text.Length >= length && MusicText.IsReleaseDate(text[..length]) && (text.Length == length || !char.IsAsciiDigit(text[length])))
            {
                return text[..length];
            }
        }

        return null;
    }

    private static string? ReadReleaseType(string? value)
    {
        // Picard writes the primary type first ("album; compilation"); only that one is kept.
        var primary = MusicText.Clean(value?.Split([';', '/'], 2)[0])?.ToLowerInvariant();
        return AlbumPrimaryType.IsKnown(primary) ? primary : null;
    }

    private static string? ReadIsrc(string? value)
    {
        var compact = value?.Replace("-", string.Empty, StringComparison.Ordinal).Trim().ToUpperInvariant();
        return MusicText.IsIsrc(compact) ? compact : null;
    }

    // MOVEMENT=4 with MOVEMENTTOTAL=4 (Vorbis, MP4), or MVIN=4/4 (ID3v2).
    private static (int? Number, int? Count) ReadMovement(TagFields fields)
    {
        var text = fields.First("MOVEMENT");
        if (text is null)
        {
            return (null, null);
        }

        var parts = text.Split('/', 2, StringSplitOptions.TrimEntries);
        var number = Positive(parts[0]);
        var count = parts.Length > 1 ? Positive(parts[1]) : Positive(fields.First("MOVEMENTTOTAL"));
        return (number, count);

        static int? Positive(string? value) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed is >= 1 and <= 999 ? parsed : null;
    }
}
