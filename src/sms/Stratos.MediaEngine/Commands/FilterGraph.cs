// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>A filter graph: chains separated by <c>;</c>, for <c>-vf</c>, <c>-af</c>, or <c>-filter_complex</c>. Immutable.</summary>
/// <remarks>The graph is passed to FFmpeg as one argument, so the escaping only has to satisfy FFmpeg's own parser, never a shell.</remarks>
public sealed class FilterGraph
{
    /// <summary>Creates a graph.</summary>
    /// <param name="chains">The chains; at least one.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="chains"/> is empty.</exception>
    public FilterGraph(params IReadOnlyList<FilterChain> chains)
    {
        ArgumentNullException.ThrowIfNull(chains);
        if (chains.Count == 0)
        {
            throw new ArgumentException("A filter graph needs at least one chain.", nameof(chains));
        }

        Chains = chains;
    }

    /// <summary>Gets the chains.</summary>
    public IReadOnlyList<FilterChain> Chains { get; }

    /// <summary>Creates a graph of one chain.</summary>
    /// <param name="filters">The filters of the chain, in order; at least one.</param>
    /// <returns>The graph.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="filters"/> is empty.</exception>
    public static FilterGraph Of(params IReadOnlyList<Filter> filters) => new(new FilterChain(filters));

    /// <summary>Writes the graph as FFmpeg reads it.</summary>
    /// <returns>The graph text.</returns>
    public override string ToString() => string.Join(';', Chains);
}
