// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>Which client application sent a request, as far as its headers say.</summary>
/// <param name="Name">The application name, or <c>unknown</c>.</param>
/// <param name="Version">The application version, or an empty string.</param>
internal readonly record struct CompatClient(string Name, string Version)
{
    private const int MaxLength = 80;

    /// <summary>Path segments that are followed by a credential in Jellyfin's API or in its clients' requests.</summary>
    private static readonly HashSet<string> _credentialSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        "socket", "keys", "token", "tokens", "apikey", "api_key", "accesstoken", "access_token",
    };

    /// <summary>Reads the client from Jellyfin's authorization header, or from the user agent when there is none.</summary>
    /// <remarks>Only the <c>Client</c> and <c>Version</c> fields are read. The token in the same header is never touched.</remarks>
    /// <param name="headers">The request headers.</param>
    /// <returns>The client; never the token, the device, or the device identifier.</returns>
    public static CompatClient From(IHeaderDictionary headers)
    {
        foreach (var name in (string[])["Authorization", "X-Emby-Authorization"])
        {
            var header = headers[name].ToString();
            if (ReadField(header, "Client") is { Length: > 0 } client)
            {
                return new CompatClient(Clean(client), Clean(ReadField(header, "Version") ?? string.Empty));
            }
        }

        var userAgent = headers.UserAgent.ToString();
        return new CompatClient(userAgent.Length == 0 ? "unknown" : Clean(userAgent), string.Empty);
    }

    /// <summary>Makes a value from a request safe to put on a log line: no control characters or line separators, bounded length.</summary>
    /// <param name="value">The value as received.</param>
    /// <param name="maxLength">The longest result.</param>
    /// <returns>The cleaned value.</returns>
    public static string Clean(string value, int maxLength = MaxLength)
    {
        var text = Uri.UnescapeDataString(value);
        if (text.Length > maxLength)
        {
            text = text[..maxLength];
        }

        return string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                // Line and paragraph separators (U+2028, U+2029) are not control characters, but log viewers break lines on them.
                span[i] = char.IsControl(source[i]) || char.GetUnicodeCategory(source[i]) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                    ? ' '
                    : source[i];
            }
        });
    }

    /// <summary>
    /// Lists the names of the query parameters that carry a value. A parameter without <c>=</c> is left out: its
    /// "name" is whatever the client wrote there, which may be a secret.
    /// </summary>
    /// <param name="query">The raw query string, with or without the leading <c>?</c>.</param>
    /// <returns>The names, comma-separated and cleaned for a log line.</returns>
    public static string ParameterNames(string query)
    {
        var names = new List<string>();
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0)
            {
                names.Add(pair[..equals]);
            }
        }

        return Clean(string.Join(',', names), 200);
    }

    /// <summary>
    /// Makes a request path safe to log: segments that could be a credential become <c>{id}</c> (an identifier or
    /// a token of 32 hexadecimal digits: Jellyfin's tokens look exactly like its item ids) or <c>{redacted}</c>, and
    /// every segment after one that carries credentials in Jellyfin's API (<c>socket</c>, <c>keys</c>, <c>token</c>,
    /// …) becomes <c>{redacted}</c>. The route's shape stays readable, which is what the log is for.
    /// </summary>
    /// <param name="path">The decoded request path.</param>
    /// <returns>The cleaned path, at most 300 characters.</returns>
    public static string PathForLog(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var segments = path.Split('/');
        var afterCredentialSegment = false;
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length == 0)
            {
                continue;
            }

            if (afterCredentialSegment)
            {
                segments[i] = "{redacted}";
            }
            else if (Guid.TryParse(segment, out _) || (segment.Length >= 16 && segment.All(char.IsAsciiHexDigit)))
            {
                segments[i] = "{id}";
            }
            else if (LooksLikeToken(segment))
            {
                segments[i] = "{redacted}";
            }
            else
            {
                afterCredentialSegment = _credentialSegments.Contains(segment);
            }
        }

        return Clean(string.Join('/', segments), 300);
    }

    /// <summary>
    /// A long run of letters and digits with both in it (a JWT, base64, a random key), as opposed to a word, a
    /// number, or a name such as <c>DisplayPreferences</c>.
    /// </summary>
    private static bool LooksLikeToken(string segment) =>
        segment.Length >= 20
        && segment.Any(char.IsAsciiDigit)
        && segment.Any(char.IsAsciiLetter)
        && segment.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~' or '=' or '+');

    /// <summary>Reads one <c>Name="value"</c> field of a <c>MediaBrowser …</c> header.</summary>
    internal static string? ReadField(string header, string field)
    {
        var search = field + "=\"";
        var at = 0;
        while ((at = header.IndexOf(search, at, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            // "Client=" must not match the end of another field name such as "MyClient=".
            var isFieldStart = at == 0 || header[at - 1] is ' ' or ',';
            var start = at + search.Length;
            var end = header.IndexOf('"', start);
            if (isFieldStart && end >= 0)
            {
                return header[start..end];
            }

            at = start;
        }

        return null;
    }
}
