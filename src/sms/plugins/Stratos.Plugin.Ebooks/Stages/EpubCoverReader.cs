// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.Plugin.Ebooks.Model;
using Stratos.Plugin.Ebooks.Reading;
using Stratos.Plugin.Ebooks.Scanning;

namespace Stratos.Plugin.Ebooks.Stages;

/// <summary>Reads the cover image out of an EPUB, for an embedded image served through VID-04's image store.</summary>
internal sealed class EpubCoverReader : IEmbeddedImageReader
{
    /// <inheritdoc/>
    public bool CanRead(string path) => EbookFileTypes.GetFormat(path) == BookFormat.Epub;

    /// <inheritdoc/>
    public Task<Result<byte[]>> ReadAsync(Stream file, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();
        var cover = EpubReader.ReadCover(file);
        return Task.FromResult(cover.IsSuccess ? cover : Result.Failure<byte[]>(ImageErrors.NotFound));
    }
}
