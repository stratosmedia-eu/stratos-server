// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Stratos.Core.ExternalRatings;
using Stratos.Core.Net;
using Stratos.Plugin.Video.Metadata.Omdb;

namespace Stratos.Plugin.Video.Tests.Metadata.Omdb;

/// <summary>Tests for the OMDb ratings (VID-08.3b): no call without a key, one call fills the sources, and the key never leaks.</summary>
public sealed class OmdbRatingsTests
{
    private const string Key = "SECRET-KEY-123";
    private static readonly Guid _item = Guid.CreateVersion7();

    /// <summary>Verifies that with no key stored nothing is called and nothing is stored.</summary>
    [Fact]
    public async Task LookupAsync_NoKey_MakesNoCall()
    {
        // Arrange
        var handler = new StubHandler(_ => Json("{\"Response\":\"True\"}"));
        var client = Client(handler, null);
        var ratings = new FakeRatings();
        var filler = new OmdbRatingsFiller(client, ratings);

        // Act
        var result = await filler.FillAsync(_item, "tt0111161", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        handler.Calls.Should().Be(0);
        ratings.Stored.Should().BeEmpty();
    }

    /// <summary>Verifies that one call with a key stores the IMDb, Rotten Tomatoes and Metacritic ratings, and no audience score.</summary>
    [Fact]
    public async Task FillAsync_WithKey_OneCallFillsThreeSources()
    {
        // Arrange
        var handler = new StubHandler(_ => Json(FullAnswer));
        var ratings = new FakeRatings();
        var filler = new OmdbRatingsFiller(Client(handler, Key), ratings);

        // Act
        var result = await filler.FillAsync(_item, "tt0111161", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        handler.Calls.Should().Be(1);
        ratings.Stored.Select(rating => (rating.Source, rating.Value, rating.Scale, rating.VoteCount)).Should().BeEquivalentTo(
        [
            (ExternalRatingSource.Imdb, 9.3, 10.0, (int?)2_800_000),
            (ExternalRatingSource.RottenTomatoesCritics, 89.0, 100.0, (int?)null),
            (ExternalRatingSource.Metacritic, 82.0, 100.0, (int?)null),
        ]);
    }

    /// <summary>Verifies that a transport failure is a fixed error that never carries the request address or the key.</summary>
    [Fact]
    public async Task LookupAsync_TransportFails_ErrorNeverCarriesTheKey()
    {
        // Arrange
        var handler = new StubHandler(request => throw new HttpRequestException("could not reach " + request.RequestUri));
        var client = Client(handler, Key);

        // Act
        var result = await client.LookupAsync("tt0111161", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be(OmdbErrors.Unavailable.Code);
        result.Error.Message.Should().NotContain(Key).And.NotContain("apikey").And.NotContain("omdbapi");
    }

    /// <summary>Verifies that a title OMDb does not know keeps what is stored, and that a value out of its scale is dropped alone.</summary>
    [Fact]
    public async Task FillAsync_UnknownTitleAndBadValue_KeepsStoredAndDropsOnlyTheBadValue()
    {
        // Arrange
        var unknown = new FakeRatings();
        await unknown.ReplaceAsync(_item, [ExternalRating.Create(_item, ExternalRatingSource.Metacritic, 60, 100, null).Value], TestContext.Current.CancellationToken);
        var notFound = new OmdbRatingsFiller(Client(new StubHandler(_ => Json("{\"Response\":\"False\",\"Error\":\"Movie not found!\"}")), Key), unknown);
        await notFound.FillAsync(_item, "tt0111161", TestContext.Current.CancellationToken);

        var badValue = new FakeRatings();
        var bad = new OmdbRatingsFiller(Client(new StubHandler(_ => Json("{\"Response\":\"True\",\"imdbRating\":\"7.1\",\"imdbVotes\":\"900\",\"Ratings\":[{\"Source\":\"Rotten Tomatoes\",\"Value\":\"150%\"}],\"Metascore\":\"N/A\"}")), Key), badValue);
        await bad.FillAsync(_item, "tt0111161", TestContext.Current.CancellationToken);

        // Assert
        unknown.ReplaceCalls.Should().Be(1, "only the seeding call; the unknown title changed nothing");
        unknown.Stored.Should().ContainSingle().Which.Source.Should().Be(ExternalRatingSource.Metacritic);
        badValue.Stored.Should().ContainSingle().Which.Source.Should().Be(ExternalRatingSource.Imdb);
    }

    /// <summary>Verifies that OMDb's refusal of a candidate key is reported as a rejected key.</summary>
    [Fact]
    public async Task CheckKeyAsync_RefusedKey_ReportsKeyRejected()
    {
        // Arrange
        var client = Client(new StubHandler(_ => Json("{\"Response\":\"False\",\"Error\":\"Invalid API key!\"}")), null);

        // Act
        var result = await client.CheckKeyAsync("wrong", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be(OmdbErrors.KeyRejected.Code);
    }

    private const string FullAnswer = "{\"Response\":\"True\",\"imdbRating\":\"9.3\",\"imdbVotes\":\"2,800,000\",\"Metascore\":\"82\",\"Ratings\":[{\"Source\":\"Internet Movie Database\",\"Value\":\"9.3/10\"},{\"Source\":\"Rotten Tomatoes\",\"Value\":\"89%\"},{\"Source\":\"Metacritic\",\"Value\":\"82/100\"}]}";

    private static OmdbClient Client(StubHandler handler, string? key)
    {
        var http = new HttpClient(handler);
        var keys = new FakeKeys(key);
        return new OmdbClient(new FixedFactory(http), Options.Create(new OmdbOptions()), keys);
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class FakeKeys(string? key) : IProviderKeyStore
    {
        public bool Contains(string providerId) => key is not null;

        public Task<string?> FindAsync(string providerId, CancellationToken cancellationToken = default) => Task.FromResult(key);

        public Task SaveAsync(string providerId, string apiKey, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> DeleteAsync(string providerId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class FixedFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }

    private sealed class FakeRatings : IExternalRatingStore
    {
        public List<ExternalRating> Stored { get; private set; } = [];

        public int ReplaceCalls { get; private set; }

        public Task<IReadOnlyList<ExternalRating>> ListAsync(Guid itemId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExternalRating>>(Stored);

        public Task ReplaceAsync(Guid itemId, IReadOnlyList<ExternalRating> ratings, CancellationToken cancellationToken = default)
        {
            ReplaceCalls++;
            Stored = [.. ratings];
            return Task.CompletedTask;
        }
    }
}
