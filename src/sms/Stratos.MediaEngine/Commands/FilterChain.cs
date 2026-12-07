// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.MediaEngine.Commands;

/// <summary>Filters applied one after another, with optional link labels in front and behind (<c>[0:v]scale=…,format=…[out]</c>). Immutable.</summary>
public sealed class FilterChain
{
    /// <summary>Creates a chain.</summary>
    /// <param name="filters">The filters, in order; at least one.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="filters"/> is empty.</exception>
    public FilterChain(params IReadOnlyList<Filter> filters)
        : this([], filters, [])
    {
    }

    private FilterChain(IReadOnlyList<string> inputs, IReadOnlyList<Filter> filters, IReadOnlyList<string> outputs)
    {
        ArgumentNullException.ThrowIfNull(filters);
        if (filters.Count == 0)
        {
            throw new ArgumentException("A filter chain needs at least one filter.", nameof(filters));
        }

        Inputs = inputs;
        Filters = filters;
        Outputs = outputs;
    }

    /// <summary>Gets the labels the chain reads from (<c>0:v</c>, <c>sub</c>).</summary>
    public IReadOnlyList<string> Inputs { get; }

    /// <summary>Gets the filters, in order.</summary>
    public IReadOnlyList<Filter> Filters { get; }

    /// <summary>Gets the labels the chain writes to.</summary>
    public IReadOnlyList<string> Outputs { get; }

    /// <summary>Returns a copy that reads from one more labelled link.</summary>
    /// <param name="label">The label without brackets: a stream specifier (<c>0:v:0</c>) or another chain's output.</param>
    /// <returns>The new chain.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="label"/> has a character other than letters, digits, <c>_</c>, <c>:</c>, <c>.</c>.</exception>
    public FilterChain From(string label) =>
        new([.. Inputs, FfmpegName.RequireLabel(label, nameof(label))], Filters, Outputs);

    /// <summary>Returns a copy that writes to one more labelled link.</summary>
    /// <param name="label">The label without brackets.</param>
    /// <returns>The new chain.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="label"/> is not a valid label.</exception>
    public FilterChain To(string label) =>
        new(Inputs, Filters, [.. Outputs, FfmpegName.RequireLabel(label, nameof(label))]);

    /// <summary>Writes the chain as it appears in a graph.</summary>
    /// <returns>The chain text.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        foreach (var input in Inputs)
        {
            builder.Append('[').Append(input).Append(']');
        }

        builder.AppendJoin(',', Filters);
        foreach (var output in Outputs)
        {
            builder.Append('[').Append(output).Append(']');
        }

        return builder.ToString();
    }
}
