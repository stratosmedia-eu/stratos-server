// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.MediaEngine.Commands;

/// <summary>FFmpeg's two levels of escaping for filter graphs ("Notes on filtergraph escaping" in the ffmpeg-filters manual).</summary>
/// <remarks>
/// <para>
/// FFmpeg reads a filter graph twice. First the graph parser splits the description into filters at <c>,</c> and
/// <c>;</c> and finds link labels in <c>[ ]</c>; it removes one level of <c>\</c> escapes and <c>' '</c> quotes. Then
/// each filter reads its <c>key=value</c> options, split at <c>:</c>, and removes the second level.
/// </para>
/// <para>
/// So a value is first put in single quotes (<see cref="QuoteValue"/>; inside them every character is literal, and a
/// <c>'</c> is written as <c>'\''</c>), and then the whole filter is escaped for the graph parser with a <c>\</c>
/// before each of <c>\ ' [ ] , ;</c> (<see cref="EscapeForGraph"/>). The quotes also keep leading and trailing
/// spaces, which FFmpeg would otherwise drop.
/// </para>
/// </remarks>
internal static class FilterEscaping
{
    private const string GraphSpecials = "\\'[],;";

    /// <summary>Quotes an option value for a filter's own option parser (the first level).</summary>
    /// <param name="value">The value; any text without NUL.</param>
    /// <returns>The value in single quotes.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="value"/> contains a NUL character.</exception>
    public static string QuoteValue(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A filter value cannot contain a NUL character.", nameof(value));
        }

        return "'" + value.Replace("'", @"'\''", StringComparison.Ordinal) + "'";
    }

    /// <summary>Escapes one filter (<c>name=key=value:…</c>) for the graph parser (the second level).</summary>
    /// <param name="filter">The filter with its values quoted by <see cref="QuoteValue"/>.</param>
    /// <returns>The text to put between the <c>,</c> and <c>;</c> of a graph.</returns>
    public static string EscapeForGraph(string filter)
    {
        var builder = new StringBuilder(filter.Length + 16);
        foreach (var c in filter)
        {
            if (GraphSpecials.Contains(c, StringComparison.Ordinal))
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }
}
