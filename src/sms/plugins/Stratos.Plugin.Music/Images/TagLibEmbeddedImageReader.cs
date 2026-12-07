// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.Plugin.Music.Scanning;
using Stratos.Plugin.Music.Tags;

namespace Stratos.Plugin.Music.Images;

/// <summary>Reads covers out of audio files with TagLib#, for the embedded images of albums (MUS-02).</summary>
internal sealed class TagLibEmbeddedImageReader : IEmbeddedImageReader
{
    /// <inheritdoc/>
    public bool CanRead(string path) => AudioFileTypes.IsAudioFile(path);

    /// <inheritdoc/>
    public async Task<Result<byte[]>> ReadAsync(Stream file, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(path);
        if (AudioFileTypes.GetMimeType(path) is not { } mimeType)
        {
            return ImageErrors.NotFound;
        }

        return await Task.Run(() => Read(file, path, mimeType), cancellationToken).ConfigureAwait(false);
    }

    private static Result<byte[]> Read(Stream file, string path, string mimeType)
    {
        using var opened = TagLibTagReader.Open(file, path, mimeType);
        var pictures = opened?.Tag.Pictures ?? [];
        var picture = pictures.FirstOrDefault(each => each.Type == TagLib.PictureType.FrontCover) ?? pictures.FirstOrDefault();
        return picture is { Data.Count: > 0 } ? picture.Data.Data : ImageErrors.NotFound;
    }
}
