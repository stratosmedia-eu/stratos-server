// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.MediaServer.Images;

/// <summary>Reads an original once and makes its <see cref="ItemImage"/> record: size, BlurHash, tag (VID-04.2).</summary>
/// <param name="originals">Reads the originals.</param>
/// <param name="processor">Measures the picture and computes the BlurHash.</param>
internal sealed class ImageIngestor(ImageOriginals originals, IImageProcessor processor) : IImageIngestor
{
    /// <inheritdoc/>
    public async Task<Result<ItemImage>> IngestAsync(
        Guid itemId,
        ImageType type,
        int position,
        ImageSource source,
        Guid? rootId,
        string location,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(location);

        var loaded = await originals.LoadAsync(source, rootId, location, refresh: true, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var original = loaded.Value;
        var analysis = processor.Analyze(original.Data);
        if (analysis.IsFailure)
        {
            return analysis.Error;
        }

        var tag = ItemImage.CreateTag(itemId, type, position, location, original.SizeBytes, original.ModifiedAt);
        return new ItemImage(
            itemId, type, position, source, source is ImageSource.Local or ImageSource.Embedded ? rootId : null, location, tag,
            analysis.Value.BlurHash, analysis.Value.Width, analysis.Value.Height, original.ModifiedAt);
    }
}
