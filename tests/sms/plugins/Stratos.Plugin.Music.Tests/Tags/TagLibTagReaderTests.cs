// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Tags;

namespace Stratos.Plugin.Music.Tests.Tags;

/// <summary>Tests for <see cref="TagLibTagReader"/> against real files of every common format (MUS-02.1).</summary>
public sealed class TagLibTagReaderTests : IDisposable
{
    private static readonly Guid _release = Guid.Parse("c3ee1f2a-3f7c-4d1e-8a8e-0d7b6f3c9a11");
    private static readonly Guid _group = Guid.Parse("0c5ad2bd-5d8b-4a55-8b0b-2f6f1b3a7e22");
    private static readonly Guid _recording = Guid.Parse("8a1d5b3e-1c2d-4e5f-9a8b-7c6d5e4f3a21");
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "stratos-tests", $"tags-{Guid.CreateVersion7():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that the common fields read the same from every format.</summary>
    /// <param name="extension">The format.</param>
    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    [InlineData(".m4a")]
    [InlineData(".ogg")]
    [InlineData(".opus")]
    public async Task ReadAsync_CommonFields_ReadInEveryFormat(string extension)
    {
        // Arrange
        var path = TaggedFile.Create(Path.Combine(_folder, "track" + extension), file =>
        {
            file.Tag.Title = "  Bridge over   Troubled Water ";
            file.Tag.Album = "Bridge over Troubled Water";
            file.Tag.AlbumArtists = ["Simon & Garfunkel"];
            file.Tag.Performers = ["Simon & Garfunkel"];
            file.Tag.Composers = ["Paul Simon"];
            file.Tag.Genres = ["Folk Rock", "folk rock", "Pop"];
            file.Tag.Track = 1;
            file.Tag.Disc = 2;
            file.Tag.Year = 1970;
            file.Tag.MusicBrainzReleaseId = _release.ToString();
            file.Tag.MusicBrainzReleaseGroupId = _group.ToString();
            file.Tag.MusicBrainzTrackId = _recording.ToString();
            file.Tag.MusicBrainzReleaseType = "album";
        }, picture: [0x89, 0x50, 0x4E, 0x47]);

        // Act
        var tags = await ReadAsync(path);

        // Assert
        tags.Title.Should().Be("Bridge over Troubled Water");
        tags.Album.Should().Be("Bridge over Troubled Water");
        tags.AlbumArtist.Should().Be("Simon & Garfunkel");
        tags.AlbumArtists.Should().Equal("Simon & Garfunkel");
        tags.Artist.Should().Be("Simon & Garfunkel");
        tags.Composers.Should().Equal("Paul Simon");
        tags.Genres.Should().Equal("Folk Rock", "Pop");
        tags.TrackNumber.Should().Be(1);
        tags.DiscNumber.Should().Be(2);
        tags.ReleaseDate.Should().Be("1970");
        tags.ReleaseId.Should().Be(_release);
        tags.ReleaseGroupId.Should().Be(_group);
        tags.RecordingId.Should().Be(_recording);
        tags.ReleaseType.Should().Be("album");
        tags.HasPicture.Should().BeTrue();
    }

    /// <summary>Verifies the fields TagLib# has no property for: compilation, work and movement, lyricist, disc subtitle, dates.</summary>
    /// <param name="extension">The format.</param>
    [Theory]
    [InlineData(".flac")]
    [InlineData(".ogg")]
    [InlineData(".mp3")]
    [InlineData(".m4a")]
    public async Task ReadAsync_ExtraFields_ReadPerFormat(string extension)
    {
        // Arrange
        var path = TaggedFile.Create(Path.Combine(_folder, "extra" + extension), file =>
        {
            file.Tag.Title = "IV. Presto";
            TaggedFile.SetField(file, "WORK", "Symphony No. 9 in D minor, Op. 125");
            if (extension != ".mp3")
            {
                TaggedFile.SetField(file, "LYRICIST", "Friedrich Schiller");
            }

            TaggedFile.SetField(file, "DISCSUBTITLE", "Live in Wien");
            TaggedFile.SetField(file, "ARTISTS", "Berliner Philharmoniker", "Herbert von Karajan");
            switch (file.GetTag(TagLib.TagTypes.Xiph))
            {
                case TagLib.Ogg.XiphComment xiph:
                    xiph.IsCompilation = true;
                    xiph.SetField("MOVEMENTNAME", "Presto");
                    xiph.SetField("MOVEMENT", "4");
                    xiph.SetField("MOVEMENTTOTAL", "4");
                    xiph.SetField("DATE", "1963-10-01");
                    xiph.SetField("ORIGINALDATE", "1962");
                    break;
                case TagLib.Ogg.GroupedComment grouped:
                    var comment = grouped.Comments.First();
                    comment.IsCompilation = true;
                    comment.SetField("MOVEMENTNAME", "Presto");
                    comment.SetField("MOVEMENT", "4");
                    comment.SetField("MOVEMENTTOTAL", "4");
                    comment.SetField("DATE", "1963-10-01");
                    comment.SetField("ORIGINALDATE", "1962");
                    break;
            }

            if (file.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag id3)
            {
                id3.IsCompilation = true;
                id3.SetTextFrame("TDRC", "1963-10-01");
                id3.SetTextFrame("TDOR", "1962");
                id3.SetTextFrame("TEXT", "Friedrich Schiller");
            }

            if (file.GetTag(TagLib.TagTypes.Apple) is TagLib.Mpeg4.AppleTag apple)
            {
                apple.IsCompilation = true;
                apple.SetText(TagLib.ByteVector.FromString("©day", TagLib.StringType.Latin1), "1963-10-01");
                apple.SetDashBox("com.apple.iTunes", "ORIGINALDATE", "1962");
                apple.ClearData(TagLib.ByteVector.FromString("----", TagLib.StringType.Latin1));
                apple.SetDashBox("com.apple.iTunes", "ORIGINALDATE", "1962");
                apple.SetDashBox("com.apple.iTunes", "LYRICIST", "Friedrich Schiller");
                apple.SetDashBox("com.apple.iTunes", "DISCSUBTITLE", "Live in Wien");
                apple.SetDashBoxes("com.apple.iTunes", "ARTISTS", ["Berliner Philharmoniker", "Herbert von Karajan"]);
                apple.SetText(TagLib.ByteVector.FromString("\u00a9wrk", TagLib.StringType.Latin1), "Symphony No. 9 in D minor, Op. 125");
            }
        });

        // Act
        var tags = await ReadAsync(path);

        // Assert
        tags.IsCompilation.Should().BeTrue();
        tags.Work.Should().Be("Symphony No. 9 in D minor, Op. 125");
        tags.Lyricists.Should().Equal("Friedrich Schiller");
        tags.DiscSubtitle.Should().Be("Live in Wien");
        tags.Artists.Should().Equal("Berliner Philharmoniker", "Herbert von Karajan");
        tags.ReleaseDate.Should().Be("1963-10-01");
        tags.OriginalYear.Should().Be(1962);
        if (extension is ".flac" or ".ogg")
        {
            tags.MovementName.Should().Be("Presto");
            tags.MovementNumber.Should().Be(4);
            tags.MovementCount.Should().Be(4);
        }
    }

    /// <summary>Verifies that a slash inside a name survives in every format ("AC/DC" is one artist).</summary>
    /// <param name="extension">The format.</param>
    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    [InlineData(".m4a")]
    public async Task ReadAsync_SlashInName_StaysOneArtist(string extension)
    {
        // Arrange
        var path = TaggedFile.Create(Path.Combine(_folder, "acdc" + extension), file =>
        {
            file.Tag.Performers = ["AC/DC"];
            file.Tag.AlbumArtists = ["AC/DC"];
        });

        // Act
        var tags = await ReadAsync(path);

        // Assert
        tags.Artists.Should().Equal("AC/DC");
        tags.AlbumArtists.Should().Equal("AC/DC");
        tags.Artist.Should().Be("AC/DC");
    }

    /// <summary>Verifies that a file without tags, a file that is not audio, and an unknown extension give empty tags.</summary>
    [Fact]
    public async Task ReadAsync_NoTagsOrNotAudio_ReturnsEmpty()
    {
        // Arrange
        var untagged = TaggedFile.Create(Path.Combine(_folder, "untagged.flac"));
        var garbage = Path.Combine(_folder, "garbage.mp3");
        await File.WriteAllBytesAsync(garbage, new byte[4096], Cancel);

        // Act
        var none = await ReadAsync(untagged);
        var broken = await ReadAsync(garbage);
        var unknown = await new TagLibTagReader().ReadAsync(new MemoryStream(), "notes.txt", Cancel);

        // Assert
        none.Title.Should().BeNull();
        none.HasPicture.Should().BeFalse();
        broken.Should().BeEquivalentTo(AudioTags.Empty);
        unknown.Should().BeSameAs(AudioTags.Empty);
    }

    private static async Task<AudioTags> ReadAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        return await new TagLibTagReader().ReadAsync(stream, path, Cancel);
    }
}
