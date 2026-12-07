// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.Plugin.Comics.Model;
using Stratos.Plugin.Comics.Reading;
using Stratos.Plugin.Comics.Scanning;

namespace Stratos.Plugin.Comics.Stages;

/// <summary>
/// Reads a comic's cover out of its archive, for an embedded image served through VID-04's image store: the page
/// ComicInfo marks as front cover, else the first page.
/// </summary>
internal sealed class ComicCoverReader : IEmbeddedImageReader
{
    /// <inheritdoc/>
    public bool CanRead(string path) => ComicFileTypes.GetFormat(path) is { } format && format != ComicFormat.Pdf;

    /// <inheritdoc/>
    public Task<Result<byte[]>> ReadAsync(Stream file, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();
        var read = ComicArchive.Read(file);
        if (read.IsFailure)
        {
            return Task.FromResult(Result.Failure<byte[]>(ImageErrors.NotFound));
        }

        var pages = read.Value.Pages;
        var cover = pages.FirstOrDefault(page => page.Type == PageType.FrontCover) ?? pages[0];
        file.Seek(0, SeekOrigin.Begin);
        var image = ComicArchive.ReadPage(file, cover.EntryName);
        return Task.FromResult(image.IsSuccess ? image : Result.Failure<byte[]>(ImageErrors.NotFound));
    }
}
