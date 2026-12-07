// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;
using Stratos.Core.Results;
using Stratos.Plugin.Comics.Model;

namespace Stratos.Plugin.Comics.Reading;

/// <summary>
/// Reads a comic archive (ZIP, RAR, 7-Zip, TAR; found by content, so a <c>.cbr</c> that is really a ZIP works): its page
/// images in natural order and its <c>ComicInfo.xml</c>. Nothing is extracted to disk.
/// </summary>
/// <remarks>
/// Hardened against hostile files (SEC-05): an archive with too many entries is refused; entry names that are absolute,
/// climb with <c>..</c>, or hold control characters are ignored (pages are addressed by their index later, never by a
/// name on disk); an entry is read only up to a limit counted on the bytes actually inflated (a zip bomb lies about its
/// size); encrypted entries are skipped; ComicInfo.xml has no DTD and a size limit.
/// </remarks>
public static class ComicArchive
{
    /// <summary>The most entries an archive may have.</summary>
    public const int MaxEntries = 10_000;

    /// <summary>The largest page image read, in bytes once inflated.</summary>
    public const int MaxPageBytes = 64 * 1024 * 1024;

    private static readonly string[] _imageExtensions = [".jpg", ".jpeg", ".png", ".webp", ".gif", ".avif", ".jxl", ".bmp"];

    /// <summary>Reads what a comic archive holds.</summary>
    /// <param name="file">The file, readable and seekable.</param>
    /// <returns>
    /// The pages in reading order (with ComicInfo's page facts merged in) and ComicInfo; <see cref="ComicErrors.NoPages"/>;
    /// or <see cref="ComicErrors.Malformed"/>.
    /// </returns>
    /// <exception cref="IOException">Thrown when reading the file itself fails (the share went away).</exception>
    public static Result<(IReadOnlyList<ComicPage> Pages, ComicInfo Info)> Read(Stream file)
    {
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            using var archive = ArchiveFactory.OpenArchive(file, new ReaderOptions { LeaveStreamOpen = true });
            var entries = archive.Entries.Take(MaxEntries + 1).ToArray();
            if (entries.Length > MaxEntries)
            {
                return ComicErrors.Malformed;
            }

            var usable = entries.Where(entry => !entry.IsDirectory && !entry.IsEncrypted && IsSafeName(entry.Key)).ToArray();
            var images = usable
                .Where(entry => IsImage(entry.Key!) && !IsHiddenName(entry.Key!))
                .OrderBy(entry => entry.Key, NaturalOrder.Instance)
                .ToArray();
            if (images.Length == 0)
            {
                return ComicErrors.NoPages;
            }

            var infoEntry = usable.FirstOrDefault(entry => string.Equals(Path.GetFileName(entry.Key), "ComicInfo.xml", StringComparison.OrdinalIgnoreCase));
            var info = infoEntry is not null && ReadEntry(infoEntry, ComicInfo.MaxBytes) is { } bytes ? ComicInfo.Parse(bytes) : ComicInfo.Empty;
            IReadOnlyList<ComicPage> pages =
            [
                .. images.Select((entry, index) => info.Pages.TryGetValue(index, out var facts)
                    ? facts with { EntryName = entry.Key!, SizeBytes = Math.Max(0, entry.Size) }
                    : new ComicPage(entry.Key!, Math.Max(0, entry.Size))),
            ];
            return (pages, info);
        }
        catch (Exception exception) when (exception is SharpCompressException or InvalidOperationException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            // Not an archive, or a broken or unsupported one: never the scan's crash.
            return ComicErrors.Malformed;
        }
    }

    /// <summary>Reads one page image.</summary>
    /// <param name="file">The file, readable and seekable.</param>
    /// <param name="entryName">The page's entry, as <see cref="Read"/> returned it.</param>
    /// <returns>The image's bytes, <see cref="ComicErrors.NoPages"/> when there is no such page, or <see cref="ComicErrors.Malformed"/>.</returns>
    /// <exception cref="IOException">Thrown when reading the file itself fails.</exception>
    public static Result<byte[]> ReadPage(Stream file, string entryName)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(entryName);
        try
        {
            using var archive = ArchiveFactory.OpenArchive(file, new ReaderOptions { LeaveStreamOpen = true });
            var entry = archive.Entries.Take(MaxEntries).FirstOrDefault(each => !each.IsDirectory && !each.IsEncrypted && string.Equals(each.Key, entryName, StringComparison.Ordinal));
            return entry is null ? ComicErrors.NoPages
                : ReadEntry(entry, MaxPageBytes) is { } bytes ? bytes
                : ComicErrors.Malformed;
        }
        catch (Exception exception) when (exception is SharpCompressException or InvalidOperationException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            return ComicErrors.Malformed;
        }
    }

    /// <summary>Tells whether an entry name is one a page may have.</summary>
    /// <param name="name">The name as the archive gives it.</param>
    /// <returns><c>false</c> for an empty or absolute name, one that climbs with <c>..</c>, or one with control characters.</returns>
    internal static bool IsSafeName(string? name) =>
        !string.IsNullOrEmpty(name)
        && name.Length <= 1024
        && name[0] is not ('/' or '\\')
        && !(name.Length > 1 && name[1] == ':')
        && !name.Any(char.IsControl)
        && !name.Split('/', '\\').Any(segment => segment == "..");

    private static bool IsImage(string name) => _imageExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    // macOS resource forks and folders ("__MACOSX/", "._001.jpg") and hidden files are not pages.
    private static bool IsHiddenName(string name) => name.Split('/', '\\').Any(segment => segment.StartsWith('.') || segment == "__MACOSX");

    // Reads one entry up to a limit counted on what is inflated, never trusting the size the archive claims.
    private static byte[]? ReadEntry(IArchiveEntry entry, int maxBytes)
    {
        if (entry.Size > maxBytes)
        {
            return null;
        }

        using var stream = entry.OpenEntryStream();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
