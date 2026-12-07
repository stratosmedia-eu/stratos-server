// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;

namespace Stratos.MediaEngine.Commands;

/// <summary>One FFmpeg filter with named options, such as <c>scale</c> with <c>w=1280</c> and <c>h=-2</c>. Immutable.</summary>
/// <remarks>
/// Values are data and may hold anything (a subtitle file path with quotes, colons, and commas): they are escaped by
/// FFmpeg's rules when the graph is written (<see cref="FilterEscaping"/>). Names are checked instead.
/// </remarks>
public sealed class Filter
{
    private readonly IReadOnlyList<KeyValuePair<string, string>> _options;

    /// <summary>Creates a filter without options.</summary>
    /// <param name="name">The filter name (<c>scale</c>, <c>subtitles</c>); lower-case letters, digits, <c>_</c>.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is not such a name.</exception>
    public Filter(string name)
        : this(FfmpegName.Require(name, nameof(name)), [])
    {
    }

    private Filter(string name, IReadOnlyList<KeyValuePair<string, string>> options)
    {
        Name = name;
        _options = options;
    }

    /// <summary>Gets the filter name.</summary>
    public string Name { get; }

    /// <summary>Returns a copy with one more option.</summary>
    /// <param name="key">The option name; lower-case letters, digits, <c>_</c>.</param>
    /// <param name="value">The value, any text without NUL. It reaches the filter literally.</param>
    /// <returns>The new filter.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is not a valid name or <paramref name="value"/> contains NUL.</exception>
    public Filter With(string key, string value)
    {
        FfmpegName.Require(key, nameof(key));
        ArgumentNullException.ThrowIfNull(value);
        FilterEscaping.QuoteValue(value);
        return new Filter(Name, [.. _options, new KeyValuePair<string, string>(key, value)]);
    }

    /// <summary>Returns a copy with one more whole-number option.</summary>
    /// <param name="key">The option name.</param>
    /// <param name="value">The value.</param>
    /// <returns>The new filter.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is not a valid name.</exception>
    public Filter With(string key, long value) => With(key, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Returns a copy with one more decimal option, written with a <c>.</c> whatever the server's culture.</summary>
    /// <param name="key">The option name.</param>
    /// <param name="value">The value; must be finite.</param>
    /// <returns>The new filter.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is not a valid name.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="value"/> is NaN or infinite.</exception>
    public Filter With(string key, double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A filter value must be a finite number.");
        }

        return With(key, value.ToString("R", CultureInfo.InvariantCulture));
    }

    /// <summary>Writes the filter as it appears in a graph, escaped on both levels.</summary>
    /// <returns>The filter text, such as <c>scale=w=\'1280\':h=\'-2\'</c>.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder(Name);
        for (var i = 0; i < _options.Count; i++)
        {
            builder.Append(i == 0 ? '=' : ':')
                .Append(_options[i].Key)
                .Append('=')
                .Append(FilterEscaping.QuoteValue(_options[i].Value));
        }

        return FilterEscaping.EscapeForGraph(builder.ToString());
    }
}
