// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>Reads the text FFmpeg prints for <c>-version</c>, <c>-encoders</c>, <c>-decoders</c>, and <c>-hwaccels</c>.</summary>
internal static partial class ToolOutputParser
{
    /// <summary>Reads the version out of the first line, <c>ffmpeg version 6.1.1-3ubuntu5 Copyright …</c>.</summary>
    /// <param name="tool">The tool name the line must start with: <c>ffmpeg</c> or <c>ffprobe</c>.</param>
    /// <param name="output">The standard output of <c>-version</c>.</param>
    /// <returns>The version token, or <c>null</c> when the output is not that tool's version banner.</returns>
    public static string? ParseVersion(string tool, string output)
    {
        var match = VersionLine().Match(output);
        return match.Success && match.Groups["tool"].Value == tool ? match.Groups["version"].Value : null;
    }

    /// <summary>Reads the codec names of <c>-encoders</c> or <c>-decoders</c>: the rows below the <c>------</c> line.</summary>
    /// <param name="output">The standard output of the listing.</param>
    /// <returns>The names; empty when the output has no table.</returns>
    public static IReadOnlySet<string> ParseCodecNames(string output)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var inTable = false;
        foreach (var line in output.AsSpan().EnumerateLines())
        {
            if (!inTable)
            {
                inTable = line.Trim().SequenceEqual("------");
                continue;
            }

            var match = CodecRow().Match(line.ToString());
            if (match.Success)
            {
                names.Add(match.Groups["name"].Value);
            }
        }

        return names;
    }

    /// <summary>Reads the methods of <c>-hwaccels</c>: the lines below the <c>Hardware acceleration methods:</c> header.</summary>
    /// <param name="output">The standard output of the listing.</param>
    /// <returns>The method names in listed order; empty when the header is missing.</returns>
    public static IReadOnlyList<string> ParseHwAccels(string output)
    {
        var methods = new List<string>();
        var inList = false;
        foreach (var line in output.AsSpan().EnumerateLines())
        {
            var text = line.Trim();
            if (!inList)
            {
                inList = text.StartsWith("Hardware acceleration methods", StringComparison.Ordinal);
                continue;
            }

            if (text.Length > 0)
            {
                methods.Add(text.ToString());
            }
        }

        return methods;
    }

    [GeneratedRegex(@"^(?<tool>ff[a-z]+) version (?<version>\S+)")]
    private static partial Regex VersionLine();

    [GeneratedRegex(@"^\s*[VAS][.FSXBD]{5}\s+(?<name>\S+)")]
    private static partial Regex CodecRow();
}
