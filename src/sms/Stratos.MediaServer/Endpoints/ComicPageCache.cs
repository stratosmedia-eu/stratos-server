// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Keeps the rendered comic pages in the image cache under a size limit.</summary>
internal static class ComicPageCache
{
    /// <summary>The fixed widths a page is rendered at.</summary>
    public static readonly int[] WidthBuckets = [320, 480, 720, 1080, 1440, 2160];

    /// <summary>The most bytes of rendered comic pages kept in the image cache before the oldest are deleted (512 MB).</summary>
    public const long MaxCacheBytes = 512L * 1024 * 1024;

    /// <summary>The file name prefix of a rendered comic page in the image cache.</summary>
    public const string FilePattern = "comic-*.webp";

    /// <summary>
    /// Rounds a requested width up to the next fixed size, so that the cache holds at most one rendered file per page and size.
    /// A width above the largest size is rendered at <see cref="ImageRequest.MaxSide"/>.
    /// </summary>
    /// <param name="width">The requested width in pixels, or <c>null</c> for the original size.</param>
    /// <returns>The width to render at, or <c>null</c> for the original size.</returns>
    public static int? BucketWidth(int? width)
    {
        if (width is null)
        {
            return null;
        }

        foreach (var bucket in WidthBuckets)
        {
            if (bucket >= width.Value)
            {
                return Math.Min(bucket, ImageRequest.MaxSide);
            }
        }

        return ImageRequest.MaxSide;
    }

    /// <summary>
    /// Deletes the least recently used rendered comic pages under <paramref name="cacheRoot"/> until their total size is at
    /// most <paramref name="maxBytes"/>. Recency is the file's last write time; a cache hit refreshes it.
    /// </summary>
    /// <param name="cacheRoot">The folder that holds the rendered pages, one sub-folder per item.</param>
    /// <param name="maxBytes">The most bytes the rendered pages may take together.</param>
    /// <returns>The number of files deleted.</returns>
    /// <remarks>
    /// Runs after a page is written. Enumerates the whole cache, which is fine for a cache that is capped in size;
    /// a file that cannot be read or deleted (in use, or removed by another request) is skipped.
    /// </remarks>
    public static int Trim(string cacheRoot, long maxBytes)
    {
        if (!Directory.Exists(cacheRoot))
        {
            return 0;
        }

        var files = new DirectoryInfo(cacheRoot)
            .EnumerateFiles(FilePattern, SearchOption.AllDirectories)
            .OrderBy(file => file.LastWriteTimeUtc)
            .ToArray();
        var total = files.Sum(file => file.Length);
        var deleted = 0;
        foreach (var file in files)
        {
            if (total <= maxBytes)
            {
                break;
            }

            try
            {
                var length = file.Length;
                file.Delete();
                total -= length;
                deleted++;
            }
            catch (IOException)
            {
                // In use or already gone: leave it for the next trim.
            }
        }

        return deleted;
    }
}
