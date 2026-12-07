// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Stratos.Core.Items;
using Stratos.Sdk.Playback;

namespace Stratos.Plugin.Video.Naming;

/// <summary>What a release name says about its file: resolution, source, codec, audio, HDR, edition and group.</summary>
/// <param name="Resolution">The vertical resolution (<c>2160</c>, <c>1080</c>, <c>720</c> …), or <c>null</c> when the name has none.</param>
/// <param name="Source">The source as the release names it (<c>BluRay</c>, <c>WEB-DL</c>, <c>WEBRip</c>, <c>HDTV</c>, <c>DVD</c>, <c>WEB</c>), or <c>null</c>.</param>
/// <param name="IsRemux"><c>true</c> when the name says it is a remux (a disc stream copied without re-encoding).</param>
/// <param name="Codec">The video codec (<c>H.264</c>, <c>H.265</c>, <c>AV1</c>, <c>XviD</c>, <c>VP9</c>), or <c>null</c>.</param>
/// <param name="Audio">The first audio codec named (<c>TrueHD</c>, <c>DTS-HD</c>, <c>DTS</c>, <c>E-AC-3</c>, <c>AC-3</c>, <c>FLAC</c>, <c>AAC</c>, <c>Opus</c>), or <c>null</c>.</param>
/// <param name="Hdr">The high dynamic range format (<c>Dolby Vision</c>, <c>HDR10</c>, <c>HDR</c>, <c>HLG</c>), or <c>null</c>.</param>
/// <param name="Edition">The edition word (<c>Directors Cut</c>, <c>Extended</c>, <c>Unrated</c>, <c>Remastered</c>, <c>IMAX</c>, <c>Theatrical</c>), or <c>null</c>.</param>
/// <param name="ReleaseGroup">The release group after the last hyphen (<c>SPARKS</c> in <c>…x264-SPARKS</c>), or <c>null</c>.</param>
internal sealed record ReleaseTokens(
    int? Resolution,
    string? Source,
    bool IsRemux,
    string? Codec,
    string? Audio,
    string? Hdr,
    string? Edition,
    string? ReleaseGroup);

/// <summary>
/// Reads the technical tokens of a release name (<c>Movie.2019.2160p.UHD.BluRay.REMUX.HDR.DTS-HD.MA.x265-GROUP</c>) into
/// <see cref="ReleaseTokens"/>. A pure function: no file system, no probe. The probe's data wins over these tokens when they
/// disagree (LNS-01.2, not in this type).
/// </summary>
internal static partial class ReleaseNameTokens
{
    private static readonly string[] _sourceOrder = ["WEBDL", "WEBRIP", "BLURAY", "HDTV", "DVD", "WEB"];
    private static readonly HashSet<string> _releaseMarkers = new(StringComparer.Ordinal) { "1080P", "2160P", "4K", "720P", "576P", "480P", "X264", "X265", "H264", "H265", "HEVC", "AV1", "XVID", "VP9", "BLURAY", "WEBDL", "WEBRIP", "HDTV", "DVD", "REMUX", "HDR", "HDR10", "DV", "HLG", "DOLBYVISION", "TRUEHD", "DTSHD", "DTS", "AC3", "EAC3", "DDP", "AAC", "FLAC", "OPUS" };
    private static readonly string[] _audioOrder = ["TRUEHD", "DTSHD", "DTS", "EAC3", "DDP", "AC3", "DD", "FLAC", "AAC", "OPUS"];

    /// <summary>Reads the release tokens of a name.</summary>
    /// <param name="name">A file name without its extension, or a folder name. Other separators than dots, spaces, underscores and brackets are allowed.</param>
    /// <returns>The tokens found; every field is <c>null</c> (or <c>false</c>) when the name does not say it.</returns>
    public static ReleaseTokens Parse(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var text = Normalize(name);
        var words = Words().Split(text).Where(word => word.Length > 0).Select(word => word.ToUpperInvariant()).ToArray();
        var set = new HashSet<string>(words, StringComparer.Ordinal);

        return new ReleaseTokens(
            Resolution: ResolutionOf(text, set),
            Source: FirstOf(_sourceOrder, set) is { } source ? SourceName(source) : null,
            IsRemux: set.Contains("REMUX"),
            Codec: CodecOf(set),
            Audio: FirstOf(_audioOrder, set) is { } audio ? AudioName(audio) : null,
            Hdr: HdrOf(set),
            Edition: EditionOf(words, set),
            ReleaseGroup: GroupOf(text, looksLikeRelease: set.Overlaps(_releaseMarkers)));
    }

    /// <summary>Merges a release name with the stored probe streams, using probe values when they are available.</summary>
    /// <param name="tokens">The tokens parsed from the file name.</param>
    /// <param name="streams">The probe streams, or <c>null</c> when no probe result is available.</param>
    /// <returns>The release tokens with resolution, codec, audio and HDR taken from the probe when it reports them.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="tokens"/> is <c>null</c>.</exception>
    /// <remarks>
    /// For a media kind, the default stream wins; otherwise the first non-attached stream of that kind is used. The file name
    /// remains the source for release source, remux, edition, and group because the probe does not report those facts.
    /// </remarks>
    public static ReleaseTokens MergeWithProbe(ReleaseTokens tokens, IReadOnlyList<MediaStream>? streams)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var video = SelectStream(streams, MediaStreamKind.Video);
        var audio = SelectStream(streams, MediaStreamKind.Audio);
        return tokens with
        {
            Resolution = video?.Height ?? tokens.Resolution,
            Codec = video is null ? tokens.Codec : VideoCodec(video.Codec) ?? video.Codec.ToUpperInvariant(),
            Audio = audio is null ? tokens.Audio : AudioCodec(audio.Codec) ?? audio.Codec.ToUpperInvariant(),
            Hdr = video?.Hdr is { } hdr ? HdrName(hdr) : tokens.Hdr,
        };
    }

    private static MediaStream? SelectStream(IReadOnlyList<MediaStream>? streams, MediaStreamKind kind)
    {
        if (streams is null)
        {
            return null;
        }

        var candidates = streams.Where(stream => stream.Kind == kind);
        return candidates.FirstOrDefault(stream => stream.IsDefault) ?? candidates.FirstOrDefault();
    }

    private static string? VideoCodec(string codec) => codec.ToLowerInvariant() switch
    {
        "h264" or "avc" or "avc1" => "H.264",
        "hevc" or "h265" or "hev1" or "hvc1" => "H.265",
        "av1" or "av01" => "AV1",
        "vp9" => "VP9",
        "mpeg4" => "MPEG-4",
        "mpeg2video" => "MPEG-2",
        "mpeg1video" => "MPEG-1",
        "vc1" => "VC-1",
        "prores" => "ProRes",
        _ => null,
    };

    private static string? AudioCodec(string codec) => codec.ToLowerInvariant() switch
    {
        "truehd" => "TrueHD",
        "dts" => "DTS",
        "dts_hd_ma" => "DTS-HD",
        "eac3" => "E-AC-3",
        "ac3" => "AC-3",
        "flac" => "FLAC",
        "aac" => "AAC",
        "opus" => "Opus",
        _ => null,
    };

    private static string? HdrName(HdrFormat format) => format switch
    {
        HdrFormat.Sdr => null,
        HdrFormat.Hdr10 => "HDR10",
        HdrFormat.Hdr10Plus => "HDR10+",
        HdrFormat.Hlg => "HLG",
        HdrFormat.DolbyVision => "Dolby Vision",
        _ => null,
    };

    private static string Normalize(string name)
    {
        // Underscores and apostrophes are separators in some names ("Movie_Name", "Director's.Cut"); the \b patterns below need them gone.
        var text = H264Dots().Replace(name.Replace('_', ' ').Replace("'", string.Empty), "H$1");
        text = WebDl().Replace(text, "WEBDL");
        text = WebRip().Replace(text, "WEBRIP");
        text = BluRay().Replace(text, "BLURAY");
        text = DiscRip().Replace(text, "BLURAY");
        text = DvdRip().Replace(text, "DVD");
        text = DolbyVision().Replace(text, "DOLBYVISION");
        text = DdPlus().Replace(text, "DDP");
        text = DdpChannels().Replace(text, "DDP ");
        text = DtsHd().Replace(text, "DTSHD");
        return AudioChannels().Replace(text, "$1 $2");
    }

    private static int? ResolutionOf(string text, HashSet<string> set)
    {
        if (set.Contains("2160P") || set.Contains("4K"))
        {
            return 2160;
        }
        if (set.Contains("1080P") || set.Contains("1080I"))
        {
            return 1080;
        }
        if (set.Contains("720P"))
        {
            return 720;
        }
        if (set.Contains("576P"))
        {
            return 576;
        }
        if (set.Contains("480P"))
        {
            return 480;
        }
        var match = Dimensions().Match(text);
        return match.Success && int.TryParse(match.Groups["height"].ValueSpan, out var height) ? height : null;
    }

    private static string? FirstOf(string[] order, HashSet<string> set)
    {
        foreach (var token in order)
        {
            if (set.Contains(token))
            {
                return token;
            }
        }

        return null;
    }

    private static string SourceName(string token) => token switch
    {
        "WEBDL" => "WEB-DL",
        "WEBRIP" => "WEBRip",
        "BLURAY" => "BluRay",
        "DVD" => "DVD",
        _ => token,
    };

    private static string AudioName(string token) => token switch
    {
        "TRUEHD" => "TrueHD",
        "DTSHD" => "DTS-HD",
        "DTS" => "DTS",
        "EAC3" or "DDP" => "E-AC-3",
        "AC3" or "DD" => "AC-3",
        "FLAC" => "FLAC",
        "AAC" => "AAC",
        _ => "Opus",
    };

    private static string? CodecOf(HashSet<string> set)
    {
        if (set.Contains("X264") || set.Contains("H264") || set.Contains("AVC"))
        {
            return "H.264";
        }
        if (set.Contains("X265") || set.Contains("H265") || set.Contains("HEVC"))
        {
            return "H.265";
        }
        if (set.Contains("AV1"))
        {
            return "AV1";
        }
        if (set.Contains("XVID"))
        {
            return "XviD";
        }
        if (set.Contains("VP9"))
        {
            return "VP9";
        }
        return null;
    }

    private static string? HdrOf(HashSet<string> set)
    {
        if (set.Contains("DV") || set.Contains("DOVI") || set.Contains("DOLBYVISION"))
        {
            return "Dolby Vision";
        }
        if (set.Contains("HDR10"))
        {
            return "HDR10";
        }
        if (set.Contains("HDR"))
        {
            return "HDR";
        }
        if (set.Contains("HLG"))
        {
            return "HLG";
        }
        return null;
    }

    private static string? EditionOf(string[] words, HashSet<string> set)
    {
        for (var index = 0; index + 1 < words.Length; index++)
        {
            if (words[index] == "DIRECTORS" && words[index + 1] == "CUT")
            {
                return "Directors Cut";
            }
        }

        if (set.Contains("EXTENDED"))
        {
            return "Extended";
        }
        if (set.Contains("UNRATED"))
        {
            return "Unrated";
        }
        if (set.Contains("REMASTERED"))
        {
            return "Remastered";
        }
        if (set.Contains("IMAX"))
        {
            return "IMAX";
        }
        if (set.Contains("THEATRICAL"))
        {
            return "Theatrical";
        }
        return null;
    }

    private static string? GroupOf(string text, bool looksLikeRelease)
    {
        // "Spider-Man" must not give the group "Man": a group is read only from a name that also carries release tokens.
        var match = TrailingGroup().Match(text);
        if (!looksLikeRelease || !match.Success)
        {
            return null;
        }
        var group = match.Groups["group"].Value;
        return IsTechnical(group) ? null : group;
    }

    private static bool IsTechnical(string word) =>
        word.ToUpperInvariant() is "X264" or "X265" or "H264" or "H265" or "HEVC" or "AVC" or "AV1" or "DTS" or "AAC" or "AC3" or "EAC3" or "DDP" or "DL" or "HDR" or "BLURAY" or "WEBDL" or "WEBRIP" or "HDTV" or "DVD" or "REMUX";

    [GeneratedRegex(@"[\s._\[\]\(\)\-\+]+")]
    private static partial Regex Words();

    [GeneratedRegex(@"\bH[ ._-]?(264|265)\b", RegexOptions.IgnoreCase)]
    private static partial Regex H264Dots();

    [GeneratedRegex(@"\bWEB[ ._-]?DL\b", RegexOptions.IgnoreCase)]
    private static partial Regex WebDl();

    [GeneratedRegex(@"\bWEB[ ._-]?RIP\b", RegexOptions.IgnoreCase)]
    private static partial Regex WebRip();

    [GeneratedRegex(@"\bBLU[ ._-]?RAY\b", RegexOptions.IgnoreCase)]
    private static partial Regex BluRay();

    [GeneratedRegex(@"\bB[DR]RIP\b", RegexOptions.IgnoreCase)]
    private static partial Regex DiscRip();

    [GeneratedRegex(@"\bDVD[ ._-]?RIP\b", RegexOptions.IgnoreCase)]
    private static partial Regex DvdRip();

    [GeneratedRegex(@"\bDolby[ ._-]?Vision\b", RegexOptions.IgnoreCase)]
    private static partial Regex DolbyVision();

    [GeneratedRegex(@"\bDDP(?=\d)", RegexOptions.IgnoreCase)]
    private static partial Regex DdpChannels();

    [GeneratedRegex(@"\bDD\+", RegexOptions.IgnoreCase)]
    private static partial Regex DdPlus();

    [GeneratedRegex(@"\bDTS[ ._-]?HD\b", RegexOptions.IgnoreCase)]
    private static partial Regex DtsHd();

    [GeneratedRegex(@"\b(AAC|FLAC|OPUS|TRUEHD|DTS|AC3|EAC3|DD)(\d\.\d)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AudioChannels();

    [GeneratedRegex(@"\b\d{3,4}x(?<height>\d{3,4})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Dimensions();

    [GeneratedRegex(@"-(?<group>[A-Za-z0-9]{2,})\]?\)?$")]
    private static partial Regex TrailingGroup();
}
