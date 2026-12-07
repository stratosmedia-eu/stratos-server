// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Audiobooks.Model;

namespace Stratos.Plugin.Audiobooks.Enrichment;

internal static class AudiobookTagReader
{
    internal static BookFileTags Read(Stream stream, string path, long durationMs)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var format = extension is ".m4b" or ".m4a" or ".mp4" ? "m4a" : extension.TrimStart('.');
        try
        {
            using var file = TagLib.File.Create(new ReadOnlyFile(path, stream), "taglib/" + format, TagLib.ReadStyle.None);
            var id3 = file.GetTag(TagLib.TagTypes.Id3v2) as TagLib.Id3v2.Tag;
            var apple = file.GetTag(TagLib.TagTypes.Apple) as TagLib.Mpeg4.AppleTag;
            string? Custom(string key) => BookText.Clean(id3 is null ? apple?.GetDashBox("com.apple.iTunes", key)
                : TagLib.Id3v2.UserTextInformationFrame.Get(id3, key, false)?.Text.FirstOrDefault());
            var authors = file.Tag.AlbumArtists.Length > 0 ? file.Tag.AlbumArtists : file.Tag.Performers;
            return new BookFileTags(BookText.Clean(file.Tag.Title), BookText.Clean(file.Tag.Album), Clean(authors), Clean(file.Tag.Composers),
                Custom("SERIES"), Custom("SERIES-PART") ?? Custom("PART"), id3 is null ? [] : ReadChapters(id3, durationMs));
        }
        catch (TagLib.CorruptFileException)
        {
            return BookFileTags.Empty;
        }
        catch (TagLib.UnsupportedFormatException)
        {
            return BookFileTags.Empty;
        }
    }

    internal static IReadOnlyList<BookChapter> ReadChapters(TagLib.Id3v2.Tag tag, long durationMs)
    {
        var chapters = new List<BookChapter>();
        foreach (var frame in tag.GetFrames<TagLib.Id3v2.ChapterFrame>().OrderBy(chapter => chapter.StartMilliseconds).Take(1000))
        {
            var start = (long)frame.StartMilliseconds;
            var end = Math.Min(frame.EndMilliseconds, durationMs);
            if (start < 0 || end <= start || (chapters.Count > 0 && start < chapters[^1].EndMs))
            {
                continue;
            }

            var title = BookText.Clean(frame.SubFrames.OfType<TagLib.Id3v2.TextInformationFrame>()
                .FirstOrDefault(each => each.FrameId.ToString() == "TIT2")?.Text.FirstOrDefault()) ?? $"Chapter {chapters.Count + 1}";
            chapters.Add(new BookChapter(title, start, end));
        }

        return chapters;
    }

    private static string[] Clean(IEnumerable<string> names) => [.. names.Select(BookText.Clean).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(100)];

    private sealed class ReadOnlyFile(string path, Stream stream) : TagLib.File.IFileAbstraction
    {
        /// <inheritdoc/>
        public string Name => Path.GetFileName(path);
        /// <inheritdoc/>
        public Stream ReadStream => stream;
        /// <inheritdoc/>
        public Stream WriteStream => throw new NotSupportedException("Audiobook tags are read-only.");
        /// <inheritdoc/>
        public void CloseStream(Stream value) { /* The storage caller owns the stream. */ }
    }
}
