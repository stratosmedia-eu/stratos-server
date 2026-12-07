// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Finds the number of a special episode named by a marker word in the file name: <c>Show - OVA 01</c>,
/// <c>[Group] Show - SP01 [1080p]</c>, <c>Show OAD2</c> (GAPS #38).
/// </summary>
internal static class SpecialEpisodeMarker
{
    private static readonly string[] _markers = ["ova", "oad", "ona", "sp", "special"];

    /// <summary>Gets the number of a special episode in a file name.</summary>
    /// <param name="fileName">The file name; bracketed groups (<c>[Group]</c>, <c>(1080p)</c>) are ignored.</param>
    /// <returns>The number after the first marker word, or <c>null</c> when the name has no marker followed by a number.</returns>
    /// <remarks>
    /// The marker is a whole word (<c>ova</c>, <c>oad</c>, <c>ona</c>, <c>sp</c>, <c>special</c>), either with its number
    /// attached (<c>SP01</c>) or followed by it (<c>OVA 01</c>). A word that merely contains one (<c>Sports 3</c>) does not count.
    /// Linear in the length of the name; a name over <see cref="NamingRegex.MaxInputLength"/> gives <c>null</c>.
    /// </remarks>
    public static int? Find(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (fileName.Length > NamingRegex.MaxInputLength)
        {
            return null;
        }

        var name = VideoFileTypes.IsVideoFile(fileName) ? Path.GetFileNameWithoutExtension(fileName) : fileName;
        string? pending = null;
        foreach (var token in BareEpisodeNumber.Tokens(name))
        {
            if (pending is not null)
            {
                // "OVA 01": the marker on its own, then the number as the next word.
                if (TryNumber(token, out var following))
                {
                    return following;
                }

                pending = null;
            }

            foreach (var marker in _markers)
            {
                if (!token.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var rest = token[marker.Length..];
                if (rest.Length == 0)
                {
                    pending = marker;
                }
                else if (TryNumber(rest, out var attached))
                {
                    // "SP01", "OVA2"
                    return attached;
                }
            }
        }

        return null;
    }

    private static bool TryNumber(string text, out int number)
    {
        number = 0;
        return text.Length is >= 1 and <= 3
            && text.All(char.IsAsciiDigit)
            && int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number);
    }
}
