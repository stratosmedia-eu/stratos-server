// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Scanning;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IVideoBitrateStore"/> must have on every database provider (ENG-04, migration 0060), with what
/// <see cref="IMediaItemRepository.ReplaceStreamsAsync"/> does with a measured rate. Each provider's test project derives
/// one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class VideoBitrateStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _modified = new DateTimeOffset(2026, 11, 1, 8, 30, 15, TimeSpan.Zero).AddTicks(1230);

    /// <summary>
    /// Verifies that a new file waits for a measurement, that a measured rate is written into the asked video stream alone,
    /// and that the version then waits no more.
    /// </summary>
    [Fact]
    public async Task SaveAsync_MeasuredRate_IsWrittenIntoThatStreamOnce()
    {
        // Arrange
        var store = await GetAsync<IVideoBitrateStore>();
        var itemId = await SeedFileAsync(1234, [Video(0, null), Video(1, null), Audio(2)]);
        var version = await store.GetUnmeasuredVersionAsync(itemId, Cancel);

        // Act
        await store.SaveAsync(itemId, 0, version!.Value, 4_200_000, Cancel);

        // Assert
        version.Should().Be(new VideoFileVersion(1234, _modified));
        (await BitratesAsync(itemId)).Should().Equal(4_200_000, null, null);
        (await store.GetUnmeasuredVersionAsync(itemId, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that a failed measurement leaves the stream empty and marks the version, so it is not tried again.</summary>
    [Fact]
    public async Task SaveAsync_FailedMeasurement_MarksTheVersion()
    {
        // Arrange
        var store = await GetAsync<IVideoBitrateStore>();
        var itemId = await SeedFileAsync(1234, [Video(0, null)]);

        // Act
        await store.SaveAsync(itemId, 0, new VideoFileVersion(1234, _modified), null, Cancel);

        // Assert
        (await BitratesAsync(itemId)).Should().Equal(new long?[] { null });
        (await store.GetUnmeasuredVersionAsync(itemId, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that a rate the stream states is never replaced by a measured one.</summary>
    [Fact]
    public async Task SaveAsync_StreamStatesItsRate_KeepsIt()
    {
        // Arrange
        var store = await GetAsync<IVideoBitrateStore>();
        var itemId = await SeedFileAsync(1234, [Video(0, 7_000_000)]);

        // Act
        await store.SaveAsync(itemId, 0, new VideoFileVersion(1234, _modified), 4_200_000, Cancel);

        // Assert
        (await BitratesAsync(itemId)).Should().Equal(7_000_000);
    }

    /// <summary>
    /// Verifies that a measurement of a version the file no longer has is dropped: nothing is written and the new version
    /// still waits.
    /// </summary>
    [Fact]
    public async Task SaveAsync_FileChangedSince_StoresNothing()
    {
        // Arrange
        var store = await GetAsync<IVideoBitrateStore>();
        var itemId = await SeedFileAsync(1234, [Video(0, null)]);
        await (await GetAsync<IScanStore>()).SaveFileAsync(itemId, 5678, _modified.AddHours(1), null, Cancel);

        // Act
        await store.SaveAsync(itemId, 0, new VideoFileVersion(1234, _modified), 4_200_000, Cancel);

        // Assert
        (await BitratesAsync(itemId)).Should().Equal(new long?[] { null });
        (await store.GetUnmeasuredVersionAsync(itemId, Cancel)).Should().Be(new VideoFileVersion(5678, _modified.AddHours(1)));
    }

    /// <summary>
    /// Verifies a new probe of the same file: a measured rate goes back into the stream that again states none, a stated
    /// rate wins, and the version stays measured.
    /// </summary>
    [Fact]
    public async Task ReplaceStreamsAsync_SameFile_KeepsTheMeasuredRateUnlessOneIsStated()
    {
        // Arrange
        var store = await GetAsync<IVideoBitrateStore>();
        var items = await GetAsync<IMediaItemRepository>();
        var itemId = await SeedFileAsync(1234, [Video(0, null), Video(1, null)]);
        await store.SaveAsync(itemId, 0, new VideoFileVersion(1234, _modified), 4_200_000, Cancel);

        // Act
        (await items.ReplaceStreamsAsync(itemId, [Video(0, null), Video(1, null)], Cancel)).IsSuccess.Should().BeTrue();
        var kept = await BitratesAsync(itemId);
        (await items.ReplaceStreamsAsync(itemId, [Video(0, 9_000_000), Video(1, null)], Cancel)).IsSuccess.Should().BeTrue();
        var stated = await BitratesAsync(itemId);

        // Assert
        kept.Should().Equal(4_200_000, null);
        stated.Should().Equal(9_000_000, null);
        (await store.GetUnmeasuredVersionAsync(itemId, Cancel)).Should().BeNull();
    }

    /// <summary>
    /// Verifies a changed file: the old rate is not put into the new streams, the new version waits again, and its
    /// measurement replaces the old one.
    /// </summary>
    [Fact]
    public async Task ReplaceStreamsAsync_ChangedFile_DropsTheOldRate()
    {
        // Arrange
        var store = await GetAsync<IVideoBitrateStore>();
        var items = await GetAsync<IMediaItemRepository>();
        var itemId = await SeedFileAsync(1234, [Video(0, null)]);
        await store.SaveAsync(itemId, 0, new VideoFileVersion(1234, _modified), 4_200_000, Cancel);
        await (await GetAsync<IScanStore>()).SaveFileAsync(itemId, 5678, _modified, null, Cancel);

        // Act
        (await items.ReplaceStreamsAsync(itemId, [Video(0, null)], Cancel)).IsSuccess.Should().BeTrue();
        var afterProbe = await BitratesAsync(itemId);
        var waiting = await store.GetUnmeasuredVersionAsync(itemId, Cancel);
        await store.SaveAsync(itemId, 0, waiting!.Value, 6_000_000, Cancel);

        // Assert
        afterProbe.Should().Equal(new long?[] { null });
        waiting.Should().Be(new VideoFileVersion(5678, _modified));
        (await BitratesAsync(itemId)).Should().Equal(6_000_000);
    }

    /// <summary>Verifies that nothing waits for an item the scan knows no file of, or whose file is missing.</summary>
    [Fact]
    public async Task GetUnmeasuredVersionAsync_NoFileOrMissingFile_IsNull()
    {
        // Arrange
        var store = await GetAsync<IVideoBitrateStore>();
        var library = await SeedLibraryAsync();
        var unrecorded = await SeedItemAsync(library.Id, library.Roots[0].Id);
        var missing = await SeedFileAsync(1234, [Video(0, null)]);
        await (await GetAsync<IScanStore>()).MarkMissingAsync([missing], _modified.AddDays(1), Cancel);

        // Act and assert
        (await store.GetUnmeasuredVersionAsync(unrecorded.Id, Cancel)).Should().BeNull();
        (await store.GetUnmeasuredVersionAsync(missing, Cancel)).Should().BeNull();
        (await store.GetUnmeasuredVersionAsync(Guid.CreateVersion7(), Cancel)).Should().BeNull();
    }

    private static MediaStream Video(int index, long? bitrate) => MediaStream.Create(index, MediaStreamKind.Video, "h264", bitrate: bitrate).Value;

    private static MediaStream Audio(int index) => MediaStream.Create(index, MediaStreamKind.Audio, "aac").Value;

    private async Task<Guid> SeedFileAsync(long sizeBytes, MediaStream[] streams)
    {
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        await (await GetAsync<IScanStore>()).SaveFileAsync(item.Id, sizeBytes, _modified, null, Cancel);
        (await (await GetAsync<IMediaItemRepository>()).ReplaceStreamsAsync(item.Id, streams, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }

    private async Task<IReadOnlyList<long?>> BitratesAsync(Guid itemId) =>
        [.. (await (await GetAsync<IMediaItemRepository>()).GetStreamsAsync(itemId, Cancel)).Select(stream => stream.Bitrate)];
}
