// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Metadata;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IProviderResponseStore"/> must have on every database provider (GAPS #10): an answer comes back
/// as stored, including "not found" (no body); storing again replaces it; answers of different providers do not mix; and
/// old answers can be removed by fetch time. Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ProviderResponseStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _at = new(2026, 11, 6, 8, 30, 15, 123, TimeSpan.Zero);

    /// <summary>Verifies that a stored answer comes back with its body and both dates, and that an unknown request gives <c>null</c>.</summary>
    [Fact]
    public async Task SetAsync_ThenGet_ReturnsTheAnswer()
    {
        // Arrange
        var store = await GetAsync<IProviderResponseStore>();
        var response = new StoredProviderResponse("tmdb", "movie/1?language=en", "{\"title\":\"Lantern Keepers\"}", _at, _at.AddDays(120));

        // Act
        await store.SetAsync(response, Cancel);
        var stored = await store.GetAsync("tmdb", "movie/1?language=en", Cancel);
        var missing = await store.GetAsync("tmdb", "movie/2?language=en", Cancel);

        // Assert
        stored.Should().NotBeNull();
        stored!.Body.Should().Contain("Lantern Keepers");
        stored.FetchedAt.Should().BeCloseTo(_at, TimeSpan.FromMilliseconds(1));
        stored.NextRefreshAt.Should().BeCloseTo(_at.AddDays(120), TimeSpan.FromMilliseconds(1));
        missing.Should().BeNull();
    }

    /// <summary>Verifies that "not found" is kept as a row without a body, and that storing again replaces the answer and its dates.</summary>
    [Fact]
    public async Task SetAsync_Again_ReplacesTheAnswer()
    {
        // Arrange
        var store = await GetAsync<IProviderResponseStore>();
        await store.SetAsync(new StoredProviderResponse("tmdb", "movie/3", null, _at, _at.AddDays(1)), Cancel);
        var notFound = await store.GetAsync("tmdb", "movie/3", Cancel);

        // Act
        await store.SetAsync(new StoredProviderResponse("tmdb", "movie/3", "{\"id\":3}", _at.AddDays(2), _at.AddDays(150)), Cancel);
        var replaced = await store.GetAsync("tmdb", "movie/3", Cancel);

        // Assert
        notFound!.Body.Should().BeNull();
        replaced!.Body.Should().Be("{\"id\":3}");
        replaced.NextRefreshAt.Should().BeCloseTo(_at.AddDays(150), TimeSpan.FromMilliseconds(1));
    }

    /// <summary>Verifies that the same request of another provider is a different row.</summary>
    [Fact]
    public async Task SetAsync_SameKeyOtherProvider_IsKeptApart()
    {
        // Arrange
        var store = await GetAsync<IProviderResponseStore>();

        // Act
        await store.SetAsync(new StoredProviderResponse("tmdb", "movie/4", "{\"a\":1}", _at, _at.AddDays(10)), Cancel);
        await store.SetAsync(new StoredProviderResponse("other", "movie/4", "{\"b\":2}", _at, _at.AddDays(10)), Cancel);

        // Assert
        (await store.GetAsync("tmdb", "movie/4", Cancel))!.Body.Should().Be("{\"a\":1}");
        (await store.GetAsync("other", "movie/4", Cancel))!.Body.Should().Be("{\"b\":2}");
    }

    /// <summary>Verifies that removing by fetch time removes only that provider's older answers.</summary>
    [Fact]
    public async Task DeleteFetchedBeforeAsync_RemovesOnlyOlderAnswersOfThatProvider()
    {
        // Arrange
        var store = await GetAsync<IProviderResponseStore>();
        await store.SetAsync(new StoredProviderResponse("purge", "old", "{}", _at.AddDays(-200), _at.AddDays(1)), Cancel);
        await store.SetAsync(new StoredProviderResponse("purge", "new", "{}", _at, _at.AddDays(100)), Cancel);
        await store.SetAsync(new StoredProviderResponse("keep", "old", "{}", _at.AddDays(-200), _at.AddDays(1)), Cancel);

        // Act
        var removed = await store.DeleteFetchedBeforeAsync("purge", _at.AddDays(-183), Cancel);

        // Assert
        removed.Should().Be(1);
        (await store.GetAsync("purge", "old", Cancel)).Should().BeNull();
        (await store.GetAsync("purge", "new", Cancel)).Should().NotBeNull();
        (await store.GetAsync("keep", "old", Cancel)).Should().NotBeNull();
    }
}
