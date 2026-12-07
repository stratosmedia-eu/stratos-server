// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Frozen;
using TagLib;
using TagLib.Id3v2;
using TagLib.Mpeg4;
using TagLib.Ogg;

namespace Stratos.Plugin.Music.Tags;

/// <summary>
/// Reads the tag fields TagLib# has no common property for, by their Vorbis comment name, from Vorbis comments, ID3v2,
/// and MP4. The names in the other formats are the ones MusicBrainz Picard writes.
/// </summary>
/// <param name="file">The opened file.</param>
internal sealed class TagFields(TagLib.File file)
{
    // Vorbis name → ID3v2 frame (four letters) or user text frame (TXXX description).
    private static readonly FrozenDictionary<string, string> _id3 = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ARTIST"] = "TPE1",
        ["ALBUMARTIST"] = "TPE2",
        ["CONDUCTOR"] = "TPE3",
        ["REMIXER"] = "TPE4",
        ["LYRICIST"] = "TEXT",
        ["DISCSUBTITLE"] = "TSST",
        ["ISRC"] = "TSRC",
        ["MOVEMENTNAME"] = "MVNM",
        ["MOVEMENT"] = "MVIN",
        ["ARTISTS"] = "TXXX:ARTISTS",
        ["ALBUMARTISTS"] = "TXXX:ALBUMARTISTS",
        ["ARRANGER"] = "TXXX:ARRANGER",
        ["WORK"] = "TXXX:WORK",
        ["ORIGINALYEAR"] = "TXXX:originalyear",
        ["MUSICBRAINZ_RELEASETRACKID"] = "TXXX:MusicBrainz Release Track Id",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // Vorbis name → MP4 atom (four characters, © as in iTunes) or freeform atom (---- com.apple.iTunes, by name).
    private static readonly FrozenDictionary<string, string> _mp4 = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ARTIST"] = "©ART",
        ["ALBUMARTIST"] = "aART",
        ["DATE"] = "©day",
        ["WORK"] = "©wrk",
        ["MOVEMENTNAME"] = "©mvn",
        ["MUSICBRAINZ_RELEASETRACKID"] = "----:MusicBrainz Release Track Id",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private const string AppleMean = "com.apple.iTunes";

    /// <summary>Gets every value of a field.</summary>
    /// <param name="name">The Vorbis comment name, upper case (<c>ARTISTS</c>).</param>
    /// <returns>The values; empty when the file has none.</returns>
    public IReadOnlyList<string> All(string name)
    {
        if (Xiph() is { Count: > 0 } comments)
        {
            return [.. comments.SelectMany(comment => comment.GetField(name) ?? [])];
        }

        // Picard's frame or atom first; then a user text frame or freeform atom under the Vorbis name, which other taggers write.
        if (file.GetTag(TagTypes.Id3v2) is TagLib.Id3v2.Tag id3)
        {
            return ReadId3(id3, name) is { Length: > 0 } values ? values : UserTextInformationFrame.Get(id3, name, StringType.UTF8, false, false)?.Text ?? [];
        }

        return file.GetTag(TagTypes.Apple) is AppleTag apple
            ? ReadApple(apple, name) is { Length: > 0 } atoms ? atoms : apple.GetDashBoxes(AppleMean, name) ?? []
            : [];
    }

    /// <summary>Gets the first value of a field.</summary>
    /// <param name="name">The Vorbis comment name, upper case.</param>
    /// <returns>The value, or <c>null</c>.</returns>
    public string? First(string name) => All(name).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    /// <summary>Tells whether the file marks its album as a compilation (<c>COMPILATION=1</c>, <c>TCMP</c>, <c>cpil</c>).</summary>
    /// <returns><c>true</c> for a compilation.</returns>
    public bool IsCompilation()
    {
        if (Xiph() is { Count: > 0 } comments)
        {
            return comments.Any(comment => comment.IsCompilation);
        }

        return file.GetTag(TagTypes.Id3v2) is TagLib.Id3v2.Tag { IsCompilation: true }
            || file.GetTag(TagTypes.Apple) is AppleTag { IsCompilation: true };
    }

    private List<XiphComment> Xiph() => file.GetTag(TagTypes.Xiph) switch
    {
        XiphComment comment => [comment],
        GroupedComment grouped => [.. grouped.Comments],
        _ => [],
    };

    private static string[] ReadId3(TagLib.Id3v2.Tag id3, string name)
    {
        if (name == "DATE")
        {
            // ID3v2.4 keeps the date in TDRC; 2.3 splits it into TYER (year) and TDAT (DDMM).
            return First(id3, "TDRC") is { } recorded ? [recorded]
                : First(id3, "TYER") is { } year ? [First(id3, "TDAT") is { Length: 4 } dayMonth ? $"{year}-{dayMonth[2..]}-{dayMonth[..2]}" : year]
                : [];
        }

        if (name == "ORIGINALDATE")
        {
            return First(id3, "TDOR") is { } original ? [original] : First(id3, "TORY") is { } originalYear ? [originalYear] : [];
        }

        if (!_id3.TryGetValue(name, out var frame))
        {
            return [];
        }

        if (frame.StartsWith("TXXX:", StringComparison.Ordinal))
        {
            return UserTextInformationFrame.Get(id3, frame[5..], StringType.UTF8, false, false)?.Text ?? [];
        }

        return Frame(id3, frame);
    }

    // A text frame, or one TagLib# does not know (MVNM, MVIN: iTunes' movement frames): encoding byte, then text.
    private static string[] Frame(TagLib.Id3v2.Tag id3, string id)
    {
        foreach (var frame in id3.GetFrames(ByteVector.FromString(id, StringType.Latin1)))
        {
            switch (frame)
            {
                case TextInformationFrame text:
                    return text.Text;
                case UnknownFrame { Data.Count: > 1 } unknown:
                    var encoding = (StringType)unknown.Data[0];
                    return [.. unknown.Data.ToString(encoding, 1, unknown.Data.Count - 1).Split('\0', StringSplitOptions.RemoveEmptyEntries)];
            }
        }

        return [];
    }

    private static string? First(TagLib.Id3v2.Tag id3, string id) => Frame(id3, id).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static string[] ReadApple(AppleTag apple, string name)
    {
        if (name is "MOVEMENT" or "MOVEMENTTOTAL")
        {
            // ©mvi and ©mvc hold a 16-bit number, not text.
            var box = apple.DataBoxes(Atom(name == "MOVEMENT" ? "©mvi" : "©mvc")).FirstOrDefault();
            return box is { Data.Count: >= 2 } && box.Data.Mid(box.Data.Count - 2).ToUShort() is > 0 and var number
                ? [number.ToString(System.Globalization.CultureInfo.InvariantCulture)]
                : [];
        }

        if (_mp4.TryGetValue(name, out var atom) && !atom.StartsWith("----:", StringComparison.Ordinal))
        {
            return [.. apple.DataBoxes(Atom(atom)).Select(box => box.Text).OfType<string>()];
        }

        var freeform = _mp4.TryGetValue(name, out var mapped) ? mapped[5..] : name;
        return apple.GetDashBoxes(AppleMean, freeform) ?? [];
    }

    private static ByteVector Atom(string name) => ByteVector.FromString(name, StringType.Latin1);
}
