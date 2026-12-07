// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Scanning;

/// <summary>
/// What a track's file name says when its tags say nothing: <c>03 - Title.flac</c>, <c>03. Title.mp3</c>,
/// <c>1-03 Title.flac</c> (disc 1, track 3), or just <c>Title.ogg</c>.
/// </summary>
/// <param name="Title">The title; the file name without its extension when nothing else is left.</param>
/// <param name="TrackNumber">The track number, when the name starts with one.</param>
/// <param name="DiscNumber">The disc number, from a <c>D-TT</c> prefix.</param>
public sealed partial record TrackFileName(string Title, int? TrackNumber, int? DiscNumber)
{
    /// <summary>Reads a file name.</summary>
    /// <param name="fileName">The name, with or without its folder.</param>
    /// <returns>What the name says.</returns>
    public static TrackFileName Parse(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var name = Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]);
        var match = NumberedName().Match(name);
        if (!match.Success)
        {
            return new(MusicText.Clean(name) ?? fileName, null, null);
        }

        var title = MusicText.Clean(match.Groups["title"].Value);
        var track = int.Parse(match.Groups["track"].Value, CultureInfo.InvariantCulture);
        int? disc = match.Groups["disc"].Success ? int.Parse(match.Groups["disc"].Value, CultureInfo.InvariantCulture) : null;

        // "1984.mp3" is a title, not track 1984.
        return title is null || track is 0 or > 999 ? new(MusicText.Clean(name) ?? fileName, null, null) : new(title, track, disc is 0 ? null : disc);
    }

    [GeneratedRegex(@"^(?:(?<disc>[0-9]{1,2})[-.])?(?<track>[0-9]{1,3})(?:\s*[-._)]\s*|\s+)(?<title>.+)$")]
    private static partial Regex NumberedName();
}
