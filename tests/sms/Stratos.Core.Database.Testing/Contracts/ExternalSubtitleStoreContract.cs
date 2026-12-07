// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Subtitles;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IExternalSubtitleStore"/> and the one track list of an item must have on every database
/// provider (SUB-01). Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ExternalSubtitleStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _modified = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that stored files come back as saved, ordered by path in binary order, and that a second call replaces them.</summary>
    [Fact]
    public async Task ReplaceAsync_Files_ComeBackOrderedAndAreReplaced()
    {
        // Arrange
        var store = await GetAsync<IExternalSubtitleStore>();
        var item = await SeedAsync();
        ExternalSubtitle[] files =
        [
            Subtitle(item.Id, "Film/Film.hr.srt", "hrv"),
            Subtitle(item.Id, "Film/Film.Z.srt", null),
            Subtitle(item.Id, "Film/Film.en.forced.srt", "eng", forced: true),
        ];

        // Act
        await store.ReplaceAsync(item.Id, files, Cancel);
        var stored = await store.ListAsync(item.Id, Cancel);
        await store.ReplaceAsync(item.Id, [files[0]], Cancel);
        var replaced = await store.ListAsync(item.Id, Cancel);

        // Assert
        stored.Select(file => file.Path).Should().Equal("Film/Film.Z.srt", "Film/Film.en.forced.srt", "Film/Film.hr.srt");
        stored.Should().BeEquivalentTo(files);
        replaced.Should().Equal(files[0]);
    }

    /// <summary>Verifies that a file of another item is refused and deleting an item deletes its subtitle files.</summary>
    [Fact]
    public async Task ReplaceAsync_OtherItem_ThrowsAndDeleteRemovesTheFiles()
    {
        // Arrange
        var store = await GetAsync<IExternalSubtitleStore>();
        var item = await SeedAsync();
        await store.ReplaceAsync(item.Id, [Subtitle(item.Id, "a.srt", "eng")], Cancel);

        // Act
        var wrong = () => store.ReplaceAsync(item.Id, [Subtitle(Guid.CreateVersion7(), "b.srt", "eng")], Cancel);
        await (await GetAsync<IMediaItemRepository>()).DeleteAsync(item.Id, Cancel);

        // Assert
        await wrong.Should().ThrowAsync<ArgumentException>();
        (await store.ListAsync(item.Id, Cancel)).Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that the item detail and the browse item list the embedded streams and then the external subtitles, with
    /// indexes after the highest embedded one, flagged external.
    /// </summary>
    [Fact]
    public async Task GetDetailAsync_EmbeddedAndExternal_ListsOneTrackList()
    {
        // Arrange
        var store = await GetAsync<IExternalSubtitleStore>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var item = await SeedAsync();
        await (await GetAsync<IMediaItemRepository>()).ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 1920, height: 1080).Value,
                MediaStream.Create(1, MediaStreamKind.Audio, "ac3", language: "eng", channels: 6).Value,
                MediaStream.Create(2, MediaStreamKind.Subtitle, "subrip", language: "eng").Value,
            ],
            Cancel);
        await store.ReplaceAsync(
            item.Id,
            [Subtitle(item.Id, "Film/Film.hr.srt", "hrv"), Subtitle(item.Id, "Film/Film.en.sdh.srt", "eng", hearingImpaired: true)],
            Cancel);

        // Act
        var detail = await (await GetAsync<IMediaItemQueries>()).GetDetailAsync(item.Id, profile, Cancel);
        var browse = await (await GetAsync<IItemBrowseQueries>()).GetAsync(item.Id, profile, Cancel);

        // Assert
        foreach (var streams in new[] { detail!.Streams, browse!.Streams })
        {
            streams.Select(stream => stream.Index).Should().Equal(0, 1, 2, 3, 4);
            streams.Where(stream => stream.IsExternal).Select(stream => (stream.Index, stream.Language, stream.IsHearingImpaired)).Should().Equal((3, "eng", true), (4, "hrv", false));
            // The HLS tag comes from language_tag (embedded) or the file name (external), read back with the raw value (VID-08 Q5).
            streams.Select(stream => stream.LanguageTag).Should().Equal(null, "eng", "eng", "eng", "hrv");
            streams[3].Codec.Should().Be("subrip");
            streams[3].Kind.Should().Be(MediaStreamKind.Subtitle);
        }
    }

    private async Task<MediaItem> SeedAsync()
    {
        var library = await SeedLibraryAsync();
        return await SeedItemAsync(library.Id, library.Roots[0].Id);
    }

    private static ExternalSubtitle Subtitle(Guid itemId, string path, string? language, bool forced = false, bool hearingImpaired = false) =>
        new(itemId, path, "subrip", language, null, forced, hearingImpaired, false, 1234, _modified);
}
