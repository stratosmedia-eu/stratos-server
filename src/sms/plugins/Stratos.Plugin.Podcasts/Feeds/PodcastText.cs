// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>How feed text is cleaned before it is stored: plain text only, bounded length, absolute http(s) addresses.</summary>
/// <remarks>
/// Feeds come from anyone. Descriptions often carry HTML; it is reduced to text here so that no client ever receives
/// markup from a feed to render.
/// </remarks>
public static partial class PodcastText
{
    /// <summary>The largest number of characters in a title, author, or other short text.</summary>
    public const int MaxShortLength = 500;

    /// <summary>The largest number of characters in a description.</summary>
    public const int MaxDescriptionLength = 10_000;

    /// <summary>The largest number of characters in an address.</summary>
    public const int MaxUrlLength = 2048;

    /// <summary>Cleans a short text: markup removed, entities decoded, white space folded, cut to <see cref="MaxShortLength"/>.</summary>
    /// <param name="value">The text as found.</param>
    /// <returns>The clean text, or <c>null</c> when nothing is left.</returns>
    public static string? Line(string? value) => Plain(value, MaxShortLength);

    /// <summary>Cleans a description: markup removed, entities decoded, white space folded, cut to <see cref="MaxDescriptionLength"/>.</summary>
    /// <param name="value">The text as found.</param>
    /// <returns>The clean text, or <c>null</c> when nothing is left.</returns>
    public static string? Description(string? value) => Plain(value, MaxDescriptionLength);

    /// <summary>Reads an address from a feed.</summary>
    /// <param name="value">The address as found.</param>
    /// <returns>The address when it is absolute http or https, carries no user name or password, and is not too long; else <c>null</c>.</returns>
    public static Uri? Url(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: > 0 and <= MaxUrlLength }
            && Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && uri.UserInfo.Length == 0
            ? uri
            : null;
    }

    private static string? Plain(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        // Bounded before the tag pattern runs, whose cost grows with the length of an unclosed "<". Tags out first (a <br>
        // is a space), then entities, so an escaped "&lt;b&gt;" stays visible text.
        var bounded = value.Length > maxLength * 4 ? value[..(maxLength * 4)] : value;
        var decoded = WebUtility.HtmlDecode(Tag().Replace(bounded, " "));
        var builder = new StringBuilder(Math.Min(decoded.Length, maxLength));
        var pendingSpace = false;
        foreach (var character in decoded.Normalize(NormalizationForm.FormC))
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (char.IsControl(character))
            {
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
            if (builder.Length >= maxLength)
            {
                break;
            }
        }

        if (builder.Length > 0 && char.IsHighSurrogate(builder[^1]))
        {
            builder.Length--;
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();
}
