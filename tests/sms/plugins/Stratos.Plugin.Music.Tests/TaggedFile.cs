// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Tests;

/// <summary>Makes tagged audio files for tests: a copy of a silent fixture with the tags a test writes into it.</summary>
internal static class TaggedFile
{
    /// <summary>Creates a tagged file.</summary>
    /// <param name="path">The file to create (its extension picks the fixture); folders are created.</param>
    /// <param name="tag">Writes the tags.</param>
    /// <param name="picture">A picture to embed, if any.</param>
    /// <returns><paramref name="path"/>.</returns>
    public static string Create(string path, Action<TagLib.File>? tag = null, byte[]? picture = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence" + extension), path, overwrite: true);
        using var file = TagLib.File.Create(path);
        tag?.Invoke(file);
        if (picture is not null)
        {
            file.Tag.Pictures = [new TagLib.Picture(new TagLib.ByteVector(picture)) { Type = TagLib.PictureType.FrontCover, MimeType = "image/png" }];
        }

        file.Save();
        return path;
    }

    /// <summary>Sets a field by its Vorbis comment name in the format of the file (Vorbis comment, ID3v2 user text, MP4 freeform).</summary>
    /// <param name="file">The open file.</param>
    /// <param name="name">The Vorbis name (<c>WORK</c>).</param>
    /// <param name="values">The values.</param>
    public static void SetField(TagLib.File file, string name, params string[] values)
    {
        switch (file.GetTag(TagLib.TagTypes.Xiph, create: true))
        {
            case TagLib.Ogg.XiphComment xiph:
                xiph.SetField(name, values);
                return;
            case TagLib.Ogg.GroupedComment grouped:
                grouped.Comments.First().SetField(name, values);
                return;
        }

        if (file.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag id3)
        {
            var frame = TagLib.Id3v2.UserTextInformationFrame.Get(id3, name, TagLib.StringType.UTF8, true, false);
            frame.Text = values;
            return;
        }

        if (file.GetTag(TagLib.TagTypes.Apple) is TagLib.Mpeg4.AppleTag apple)
        {
            apple.SetDashBoxes("com.apple.iTunes", name, values);
        }
    }
}
