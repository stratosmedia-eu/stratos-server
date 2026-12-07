// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace Stratos.Plugin.Comics.Tests.Reading;

/// <summary>Builds comic archives in memory for the tests.</summary>
internal static class TestComics
{
    /// <summary>A tiny PNG (1×1, transparent).</summary>
    public static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    /// <summary>A ComicInfo.xml for a right-to-left manga volume, with page facts.</summary>
    public const string MangaInfo = """
        <?xml version="1.0" encoding="utf-8"?>
        <ComicInfo xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <Title>Romance Dawn</Title>
          <Series>One Piece</Series>
          <SeriesGroup>  Epic Saga  </SeriesGroup>
          <StoryArc> Romance  Dawn </StoryArc>
          <Number>1</Number>
          <Volume>1</Volume>
          <Summary>&lt;p&gt;A boy &lt;i&gt;sets sail&lt;/i&gt;.&lt;/p&gt;</Summary>
          <Year>1997</Year>
          <Month>12</Month>
          <Day>24</Day>
          <Writer>Eiichiro Oda</Writer>
          <Penciller>Eiichiro Oda, Assistant One</Penciller>
          <Publisher>Shueisha</Publisher>
          <LanguageISO>ja</LanguageISO>
          <Manga>YesAndRightToLeft</Manga>
          <AgeRating>Teen</AgeRating>
          <Pages>
            <Page Image="0" Type="FrontCover" ImageWidth="1200" ImageHeight="1800"/>
            <Page Image="2" DoublePage="True"/>
          </Pages>
        </ComicInfo>
        """;

    /// <summary>Builds a ZIP archive.</summary>
    /// <param name="entries">The entries by name.</param>
    /// <returns>The archive's bytes.</returns>
    public static byte[] Zip(params (string Name, byte[] Bytes)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(bytes);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>Builds a TAR archive.</summary>
    /// <param name="entries">The entries by name.</param>
    /// <returns>The archive's bytes.</returns>
    public static byte[] Tar(params (string Name, byte[] Bytes)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var writer = new TarWriter(buffer, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(bytes) });
            }
        }

        return buffer.ToArray();
    }

    /// <summary>Gets the UTF-8 bytes of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);
}
