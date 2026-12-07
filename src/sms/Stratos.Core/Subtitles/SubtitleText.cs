// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Stratos.Core.Subtitles;

/// <summary>
/// Reads subtitle text files: finds their character set (SUB-02.1) and turns SubRip into WebVTT. Both are pure and need no FFmpeg.
/// </summary>
public static partial class SubtitleText
{
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // ISO 639-2/B language code → Windows code page for files that are not Unicode. Everything else is Western (1252).
    private static readonly Dictionary<string, int> _codePages = BuildCodePages();

    /// <summary>
    /// Decodes the bytes of a subtitle file. A byte order mark decides; else UTF-8 when the bytes are valid UTF-8; else the
    /// legacy Windows code page of the language (Croatian, Slovenian, Czech, Polish, … 1250; Russian, Bulgarian … 1251; …).
    /// </summary>
    /// <param name="data">The file.</param>
    /// <param name="language">The language of the subtitles as an ISO 639-2 code (<c>hrv</c>) when known; it picks the legacy code page. Without it, bytes for š or ž (0x9A, 0x9E, 0x8A, 0x8E) mean Central European (1250), else Western (1252).</param>
    /// <returns>The text, without a byte order mark.</returns>
    public static string Decode(ReadOnlySpan<byte> data, string? language = null)
    {
        if (data.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
        {
            return Encoding.UTF8.GetString(data[3..]);
        }

        if (data.StartsWith(new byte[] { 0xFF, 0xFE }))
        {
            return Encoding.Unicode.GetString(data[2..]);
        }

        if (data.StartsWith(new byte[] { 0xFE, 0xFF }))
        {
            return Encoding.BigEndianUnicode.GetString(data[2..]);
        }

        if (LooksLikeUtf16WithoutMark(data, out var bigEndian))
        {
            return (bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode).GetString(data);
        }

        try
        {
            return _strictUtf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            return GetLegacyEncoding(data, language).GetString(data);
        }
    }

    /// <summary>Turns SubRip text into WebVTT: the header, timestamps with a dot, no cue numbers, no <c>font</c> tags, and text that is safe in WebVTT.</summary>
    /// <param name="srt">The SubRip text.</param>
    /// <returns>The WebVTT text with <c>\n</c> line ends.</returns>
    public static string SubRipToWebVtt(string srt)
    {
        ArgumentNullException.ThrowIfNull(srt);
        var lines = srt.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimStart('﻿').Split('\n');
        var output = new StringBuilder("WEBVTT\n");
        var cue = new List<string>();
        string? timing = null;

        void Flush()
        {
            if (timing is not null && cue.Count > 0)
            {
                output.Append('\n').Append(timing).Append('\n');
                foreach (var text in cue)
                {
                    output.Append(Escape(text)).Append('\n');
                }
            }

            timing = null;
            cue.Clear();
        }

        foreach (var line in lines)
        {
            if (timing is null)
            {
                var match = Timing().Match(line);
                if (match.Success)
                {
                    timing = FormatTime(match, 1) + " --> " + FormatTime(match, 5);
                }

                // A cue number, a blank line, or rubbish before the timing line: skipped.
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                Flush();
            }
            else if (Timing().IsMatch(line))
            {
                // A cue that lost its blank line: the next cue starts here.
                var match = Timing().Match(line);
                Flush();
                timing = FormatTime(match, 1) + " --> " + FormatTime(match, 5);
            }
            else
            {
                cue.Add(line.Trim());
            }
        }

        Flush();
        return output.ToString();
    }

    private static string FormatTime(Match match, int first)
    {
        var hours = int.Parse(match.Groups[first].Value, CultureInfo.InvariantCulture);
        var minutes = int.Parse(match.Groups[first + 1].Value, CultureInfo.InvariantCulture);
        var seconds = int.Parse(match.Groups[first + 2].Value, CultureInfo.InvariantCulture);
        var fraction = match.Groups[first + 3].Value.PadRight(3, '0')[..3];
        return string.Create(CultureInfo.InvariantCulture, $"{hours:00}:{minutes:00}:{seconds:00}.{fraction}");
    }

    // Allowed in WebVTT cue text: <i> <b> <u> and a few entities. Drops <font> and {\an8}-style tags, escapes the rest.
    private static string Escape(string text) =>
        CueMarkup().Replace(AssOverride().Replace(text, string.Empty), match => match.Value switch
        {
            "<" => "&lt;",
            ">" => "&gt;",
            "&" => "&amp;",
            var tag when tag.StartsWith("</font", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("<font", StringComparison.OrdinalIgnoreCase) => string.Empty,
            var other => other.ToLowerInvariant(),
        });

    private static bool LooksLikeUtf16WithoutMark(ReadOnlySpan<byte> data, out bool bigEndian)
    {
        bigEndian = false;
        var sample = Math.Min(data.Length, 400) & ~1;
        if (sample < 8)
        {
            return false;
        }

        int evenZeros = 0, oddZeros = 0;
        for (var i = 0; i < sample; i += 2)
        {
            evenZeros += data[i] == 0 ? 1 : 0;
            oddZeros += data[i + 1] == 0 ? 1 : 0;
        }

        var threshold = sample / 2 / 3;
        bigEndian = evenZeros > threshold && oddZeros == 0;
        return bigEndian || (oddZeros > threshold && evenZeros == 0);
    }

    private static Encoding GetLegacyEncoding(ReadOnlySpan<byte> data, string? language)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var codePage = language is not null && _codePages.TryGetValue(language.Split('-')[0].ToLowerInvariant(), out var known)
            ? known
            : (language is null && data.IndexOfAny(stackalloc byte[] { 0x8A, 0x8E, 0x9A, 0x9E }) >= 0 ? 1250 : 1252);

        // A replacement character instead of an exception: a file with a stray byte is still readable.
        return Encoding.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
    }

    private static Dictionary<string, int> BuildCodePages()
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var language in new[] { "hrv", "slv", "cze", "slo", "pol", "hun", "rum", "bos", "srp", "alb" })
        {
            map[language] = 1250;
        }

        foreach (var language in new[] { "rus", "ukr", "bul", "mac", "bel" })
        {
            map[language] = 1251;
        }

        foreach (var (language, codePage) in new[]
        {
            ("gre", 1253), ("tur", 1254), ("heb", 1255), ("ara", 1256), ("per", 1256),
            ("lit", 1257), ("lav", 1257), ("est", 1257), ("vie", 1258), ("tha", 874), ("jpn", 932), ("kor", 949), ("chi", 936),
        })
        {
            map[language] = codePage;
        }

        return map;
    }

    [GeneratedRegex(@"^\s*(\d{1,3}):(\d{1,2}):(\d{1,2})[,.](\d{1,3})\s*-->\s*(\d{1,3}):(\d{1,2}):(\d{1,2})[,.](\d{1,3})", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Timing();

    [GeneratedRegex(@"\{\\[^}]*\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AssOverride();

    [GeneratedRegex(@"</?(?:i|b|u)>|</?font\b[^>]*>|&(?:amp|lt|gt|nbsp|lrm|rlm);|[<>&]", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CueMarkup();
}
