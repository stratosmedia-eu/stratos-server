// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Primitives;

namespace Stratos.MediaServer.Network;

/// <summary>Reads the <c>X-Forwarded-*</c> headers and the standard <c>Forwarded</c> header (RFC 7239).</summary>
/// <remarks>
/// Only for requests from a trusted proxy: anyone can send these headers. When a value occurs more than once (one
/// per proxy), <c>For</c> keeps all of them and <c>Proto</c> and <c>Host</c> take the last one, which the nearest proxy wrote.
/// </remarks>
internal static class ForwardedHeaderParser
{
    /// <summary>The <c>Forwarded</c> header of RFC 7239.</summary>
    public const string ForwardedHeaderName = "Forwarded";

    /// <summary>The <c>X-Forwarded-For</c> header.</summary>
    public const string XForwardedForHeaderName = "X-Forwarded-For";

    /// <summary>The <c>X-Forwarded-Proto</c> header.</summary>
    public const string XForwardedProtoHeaderName = "X-Forwarded-Proto";

    /// <summary>The <c>X-Forwarded-Host</c> header.</summary>
    public const string XForwardedHostHeaderName = "X-Forwarded-Host";

    /// <summary>The most elements read back after a broken part of a <c>Forwarded</c> line, which also bounds the work.</summary>
    private const int MaxRecoveredElements = 32;

    /// <summary>Reads <c>X-Forwarded-For</c>, <c>X-Forwarded-Proto</c> and <c>X-Forwarded-Host</c>.</summary>
    /// <param name="headers">The request headers.</param>
    /// <returns>What the headers say; empty lists and <c>null</c> where a header is missing.</returns>
    public static ForwardedValues FromXForwarded(IHeaderDictionary headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        var hops = SplitList(headers[XForwardedForHeaderName]).Select(ParseNode).ToArray();
        return new ForwardedValues(hops, Last(headers[XForwardedProtoHeaderName]), Last(headers[XForwardedHostHeaderName]));
    }

    /// <summary>Reads the <c>Forwarded</c> header: one element per proxy, each with <c>for</c>, <c>proto</c> and <c>host</c>.</summary>
    /// <param name="headers">The request headers.</param>
    /// <returns>What the header says; empty lists and <c>null</c> where it is missing.</returns>
    public static ForwardedValues FromForwarded(IHeaderDictionary headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        var elements = new List<Dictionary<string, string>>();
        foreach (var value in headers[ForwardedHeaderName])
        {
            // Each header line on its own, so a broken line cannot reach into the next one. A broken line (an unclosed
            // quote, text after a quoted string) counts as one element without an address: the walk for the client
            // stops there, and nothing of it is believed (SEC-R4, H2). What a proxy appended after it is kept (SEC-R5, M1).
            if (value is not null)
            {
                elements.AddRange(ParseElements(value) ?? Recover(value));
            }
        }

        var hops = elements.Select(element => element.TryGetValue("for", out var node) ? ParseNode(node) : null).ToArray();
        var last = elements.Count > 0 ? elements[^1] : null;
        return new ForwardedValues(hops, last?.GetValueOrDefault("proto"), last?.GetValueOrDefault("host"));
    }

    /// <summary>Parses one node: <c>192.0.2.1</c>, <c>192.0.2.1:4711</c>, <c>2001:db8::1</c> or <c>[2001:db8::1]:4711</c>.</summary>
    /// <param name="value">The text of the node, with or without quotes.</param>
    /// <returns>The address, or <c>null</c> for <c>unknown</c>, an obfuscated identifier, or anything else.</returns>
    public static IPAddress? ParseNode(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var text = value.Trim().Trim('"');
        if (text.StartsWith('['))
        {
            var end = text.IndexOf(']', StringComparison.Ordinal);
            return end > 1
                && IPAddress.TryParse(text.AsSpan(1, end - 1), out var bracketed)
                && bracketed.AddressFamily == AddressFamily.InterNetworkV6
                ? bracketed
                : null;
        }

        // A bare IPv6 address has two colons or more; one colon separates an IPv4 address from its port.
        if (text.Count(c => c == ':') == 1)
        {
            text = text[..text.IndexOf(':', StringComparison.Ordinal)];
        }

        if (!IPAddress.TryParse(text, out var address))
        {
            return null;
        }

        // IPAddress also accepts short legacy forms ("10.1" is 10.0.0.1); a proxy writes all four parts.
        return address.AddressFamily == AddressFamily.InterNetwork && text.Count(c => c == '.') != 3 ? null : address;
    }

    private static IEnumerable<string> SplitList(StringValues values)
    {
        foreach (var value in values)
        {
            if (value is null)
            {
                continue;
            }

            foreach (var part in value.Split(','))
            {
                yield return part.Trim();
            }
        }
    }

    private static string? Last(StringValues values)
    {
        var last = SplitList(values).LastOrDefault();
        return string.IsNullOrEmpty(last) ? null : last;
    }

    /// <summary>
    /// Reads a broken line as one element without an address, followed by the elements after it: the longest part after
    /// one of its last <see cref="MaxRecoveredElements"/> commas that parses. A proxy that appends its own element to the
    /// client's header with a comma (<c>x=", for=198.51.100.77</c>) is then still heard, so a client cannot hide behind
    /// the proxy's address, and another rate-limit window, by sending a broken header (SEC-R5, M1).
    /// </summary>
    /// <remarks>
    /// The recovered part may hold text the client wrote inside its broken quote. That gives the client nothing it could
    /// not write as well-formed elements: the walk for the client starts at the right, at what the nearest proxy wrote.
    /// </remarks>
    private static List<Dictionary<string, string>> Recover(string value)
    {
        List<Dictionary<string, string>> recovered = [new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)];
        List<Dictionary<string, string>>? longest = null;
        var comma = value.Length;
        for (var tried = 0; tried < MaxRecoveredElements && (comma = value.LastIndexOf(',', comma - 1)) >= 0; tried++)
        {
            if (ParseElements(value[(comma + 1)..]) is { } rest)
            {
                longest = rest;
            }

            if (comma == 0)
            {
                break;
            }
        }

        recovered.AddRange(longest ?? []);
        return recovered;
    }

    /// <summary>
    /// Splits one <c>Forwarded</c> header line into elements (by comma) and pairs (by semicolon), outside quoted strings.
    /// A quoted string (RFC 7230 §3.2.6) is a whole value, right after <c>name=</c>; inside it a backslash takes the next
    /// character as it is (a quoted pair), so <c>\"</c> does not end it.
    /// </summary>
    /// <returns>The elements, or <c>null</c> when the line is malformed: a quote that is not closed, a backslash at its
    /// end, a quote inside a token, or text after a quoted string.</returns>
    private static List<Dictionary<string, string>>? ParseElements(string value)
    {
        var elements = new List<Dictionary<string, string>>();
        var element = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pair = new StringBuilder();
        string? quotedValue = null;

        void EndPair()
        {
            var text = pair.ToString();
            pair.Clear();
            var equals = text.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0)
            {
                var name = text[..equals].Trim().ToLower(CultureInfo.InvariantCulture);
                var content = quotedValue ?? text[(equals + 1)..].Trim();

                // A repeated parameter makes the element ambiguous; the first one counts.
                element.TryAdd(name, content);
            }

            quotedValue = null;
        }

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '"')
            {
                // Only right after "name=", with a name and nothing else before it ("x=junk=\"…\"" is malformed).
                var before = pair.ToString().Trim();
                if (quotedValue is not null || before.Length < 2 || before.IndexOf('=', StringComparison.Ordinal) != before.Length - 1 || before.Any(char.IsWhiteSpace))
                {
                    return null;
                }

                var quoted = new StringBuilder();
                var closed = false;
                for (i++; i < value.Length; i++)
                {
                    if (value[i] == '\\')
                    {
                        if (++i == value.Length)
                        {
                            return null;
                        }

                        quoted.Append(value[i]);
                    }
                    else if (value[i] == '"')
                    {
                        closed = true;
                        break;
                    }
                    else
                    {
                        quoted.Append(value[i]);
                    }
                }

                if (!closed)
                {
                    return null;
                }

                quotedValue = quoted.ToString();
            }
            else if (c is ';' or ',')
            {
                EndPair();
                if (c == ',')
                {
                    elements.Add(element);
                    element = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }
            else if (quotedValue is not null && !char.IsWhiteSpace(c))
            {
                return null;
            }
            else
            {
                pair.Append(c);
            }
        }

        EndPair();
        elements.Add(element);
        return elements;
    }
}
