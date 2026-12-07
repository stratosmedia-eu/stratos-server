// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Images;

/// <summary>
/// The brand v3 pictures built into the server (BRD-11): library defaults (<c>stratos-library-*.png</c>) and item placeholders
/// (<c>stratos-placeholder-*.png</c>), embedded from <c>docs/media/Stratos_Brand_System_v3/source</c>.
/// </summary>
internal static class BrandPictures
{
    /// <summary>When the v3 pictures were approved; the Last-Modified of every answer made from them.</summary>
    public static readonly DateTimeOffset Approved = new(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Reads an embedded brand picture.</summary>
    /// <param name="fileName">The file name, for example <c>stratos-placeholder-movie.png</c>.</param>
    /// <returns>The PNG bytes, or <c>null</c> when the server carries no such picture.</returns>
    public static byte[]? Read(string fileName)
    {
        using var stream = typeof(BrandPictures).Assembly.GetManifestResourceStream("brand/" + fileName);
        if (stream is null)
        {
            return null;
        }

        using var buffer = new MemoryStream(capacity: (int)stream.Length);
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
