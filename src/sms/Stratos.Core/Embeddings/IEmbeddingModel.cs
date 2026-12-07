// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Embeddings;

/// <summary>A local model that turns text into a vector for semantic search (SEAMS-01; the model follows D-19).</summary>
/// <remarks>A seam without an implementation yet: the semantic search card may still change its shape.</remarks>
public interface IEmbeddingModel
{
    /// <summary>Gets the model's identifier and version; vectors of different models are never compared.</summary>
    string ModelId { get; }

    /// <summary>Gets the length of every vector the model returns.</summary>
    int Dimensions { get; }

    /// <summary>Computes the vector of a text.</summary>
    /// <param name="text">The text to embed.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A vector of <see cref="Dimensions"/> values.</returns>
    Task<ReadOnlyMemory<float>> EmbedAsync(string text, CancellationToken cancellationToken = default);
}
