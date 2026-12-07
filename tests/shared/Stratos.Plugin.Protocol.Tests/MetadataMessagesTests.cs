// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>Tests that the metadata contracts survive the trip through the protocol, and that bad messages are refused.</summary>
public sealed class MetadataMessagesTests
{
    /// <summary>Verifies that a request with a parent, external IDs, a root and a path comes back equal.</summary>
    [Fact]
    public void Request_RoundTrip_KeepsEveryValue()
    {
        // Arrange
        var series = new ItemIdentity(ItemKind.Series, "Babylon 5") { Year = 1993, ExternalIds = new ExternalIdsDto([new("tvdb", "70726")]) };
        var request = new MetadataRequest(new ItemIdentity(ItemKind.Episode, "The Gathering") { IndexNumber = 1, IndexNumberEnd = 2, Parent = series })
        {
            Language = "hr",
            RootId = Guid.CreateVersion7(),
            Path = "Babylon 5/Season 1/S01E01.mkv",
        };

        // Act
        var back = MetadataMessages.FromMessage(MetadataMessages.ToMessage(request));

        // Assert
        back.Should().BeEquivalentTo(request);
    }

    /// <summary>Verifies that found metadata with every field comes back equal, and the other two answers too.</summary>
    [Fact]
    public void Result_RoundTrip_KeepsEveryValue()
    {
        // Arrange
        var metadata = new ItemMetadata
        {
            Title = "Metropolis",
            OriginalTitle = "Metropolis",
            SortTitle = "Metropolis",
            Overview = "A city of the future.",
            Year = 1927,
            PremiereDate = new DateOnly(1927, 1, 10),
            RuntimeMs = 9_180_000,
            CommunityRating = 8.3,
            Genres = ["Science Fiction", "Drama"],
            ContentRatings = [new MetadataContentRating("DE", "12", 12), new MetadataContentRating("US", "NR")],
            Images = [new MetadataImage(ImageType.Primary, "https://images.example.test/m.jpg") { Language = "de", Width = 1000, Height = 1500 }, new MetadataImage(ImageType.Thumb, "folder.jpg", IsRemote: false)],
            ExternalIds = new ExternalIdsDto([new("tmdb", "19"), new("imdb", "tt0017136")]),
        };

        // Act
        var found = MetadataMessages.FromMessage(MetadataMessages.ToMessage(MetadataResult.Found(metadata)));
        var notFound = MetadataMessages.FromMessage(MetadataMessages.ToMessage(MetadataResult.NotFound()));
        var unavailable = MetadataMessages.FromMessage(MetadataMessages.ToMessage(MetadataResult.Unavailable("rate limited")));

        // Assert
        found.Metadata.Should().BeEquivalentTo(metadata);
        notFound.Status.Should().Be(MetadataStatus.NotFound);
        unavailable.Reason.Should().Be("rate limited");
    }

    /// <summary>Verifies that every media type has a protocol value and comes back.</summary>
    [Fact]
    public void MediaType_EveryValue_RoundTrips()
    {
        // Act + Assert
        Enum.GetValues<MediaType>().Should().OnlyContain(type => MetadataMessages.FromMessage(MetadataMessages.ToMessage(type)) == type);
    }

    /// <summary>Verifies that messages a valid contract value cannot come from are refused with <see cref="FormatException"/>.</summary>
    /// <param name="scenario">What is wrong.</param>
    [Theory]
    [InlineData("foundWithoutMetadata")]
    [InlineData("unavailableWithoutReason")]
    [InlineData("unspecifiedStatus")]
    [InlineData("impossibleDate")]
    [InlineData("unspecifiedImage")]
    [InlineData("requestWithoutItem")]
    [InlineData("itemWithoutKind")]
    [InlineData("rootNotUuid")]
    [InlineData("parentsTooDeep")]
    [InlineData("titleWithNul")]
    [InlineData("overviewTooLong")]
    [InlineData("tooManyGenres")]
    [InlineData("ratingNotANumber")]
    [InlineData("ratingOutOfRange")]
    [InlineData("negativeRuntime")]
    [InlineData("localImageLeavesTheRoot")]
    [InlineData("localImageAbsolute")]
    [InlineData("remoteImageFileScheme")]
    [InlineData("remoteImageWithUserInfo")]
    [InlineData("externalIdKeyNotAKey")]
    public void FromMessage_InvalidMessage_ThrowsFormatException(string scenario)
    {
        // Arrange
        var item = new V1.ItemIdentity { Kind = "movie", Title = "Metropolis" };
        Action act = scenario switch
        {
            "foundWithoutMetadata" => () => MetadataMessages.FromMessage(new V1.GetMetadataResponse { Status = V1.MetadataStatus.Found }),
            "unavailableWithoutReason" => () => MetadataMessages.FromMessage(new V1.GetMetadataResponse { Status = V1.MetadataStatus.Unavailable }),
            "unspecifiedStatus" => () => MetadataMessages.FromMessage(new V1.GetMetadataResponse()),
            "impossibleDate" => () => MetadataMessages.FromMessage(new V1.ItemMetadata { PremiereDate = new V1.Date { Year = 2025, Month = 2, Day = 30 } }),
            "unspecifiedImage" => () => MetadataMessages.FromMessage(new V1.ItemMetadata { Images = { new V1.Image { Location = "a.jpg" } } }),
            "requestWithoutItem" => () => MetadataMessages.FromMessage(new V1.MetadataRequest()),
            "itemWithoutKind" => () => MetadataMessages.FromMessage(new V1.MetadataRequest { Item = new V1.ItemIdentity { Title = "x" } }),
            "rootNotUuid" => () => MetadataMessages.FromMessage(new V1.MetadataRequest { Item = item, RootId = "root" }),
            "parentsTooDeep" => () => MetadataMessages.FromMessage(new V1.MetadataRequest { Item = Nest(item, MetadataMessages.MaxParentDepth + 1) }),
            "titleWithNul" => () => MetadataMessages.FromMessage(new V1.ItemMetadata { Title = "Metro\0polis" }),
            "overviewTooLong" => () => MetadataMessages.FromMessage(new V1.ItemMetadata { Overview = new string('a', MetadataMessages.MaxOverviewLength + 1) }),
            "tooManyGenres" => () => MetadataMessages.FromMessage(new V1.ItemMetadata { Genres = { Enumerable.Repeat("Drama", MetadataMessages.MaxListCount + 1) } }),
            "ratingNotANumber" => () => MetadataMessages.FromMessage(new V1.ItemMetadata { CommunityRating = double.NaN }),
            "ratingOutOfRange" => () => MetadataMessages.FromMessage(new V1.ItemMetadata { CommunityRating = 11 }),
            "negativeRuntime" => () => MetadataMessages.FromMessage(new V1.ItemMetadata { RuntimeMs = -1 }),
            "localImageLeavesTheRoot" => () => MetadataMessages.FromMessage(Image("../../etc/passwd", isRemote: false)),
            "localImageAbsolute" => () => MetadataMessages.FromMessage(Image("/etc/passwd", isRemote: false)),
            "remoteImageFileScheme" => () => MetadataMessages.FromMessage(Image("file:///etc/passwd", isRemote: true)),
            "remoteImageWithUserInfo" => () => MetadataMessages.FromMessage(Image("https://user:pass@images.example.test/a.jpg", isRemote: true)),
            _ => () => MetadataMessages.FromMessage(new V1.ItemMetadata { ExternalIds = { ["TMDB ID"] = "19" } }),
        };

        // Assert
        act.Should().Throw<FormatException>();
    }

    /// <summary>Verifies that a provider description is read with its kinds and priority, and that a worker cannot jump the queue.</summary>
    [Fact]
    public void ProviderInfo_ValidAndInvalid_AreReadOrRefused()
    {
        // Arrange
        var valid = new V1.ProviderInfo { Name = "sample", MediaType = V1.MediaType.Video, SupportedKinds = { "movie", "movie", "series" } };
        var first = new V1.ProviderInfo { Name = "sample", MediaType = V1.MediaType.Video, SupportedKinds = { "movie" }, Priority = int.MinValue };
        var unnamed = new V1.ProviderInfo { Name = "Sample!", MediaType = V1.MediaType.Video, SupportedKinds = { "movie" } };

        // Act
        var read = MetadataMessages.FromMessage(valid);
        var jump = () => MetadataMessages.FromMessage(first);
        var badName = () => MetadataMessages.FromMessage(unnamed);

        // Assert
        read.Should().BeEquivalentTo(new ProviderDescription("sample", MediaType.Video, [ItemKind.Movie, ItemKind.Series], 100));
        jump.Should().Throw<FormatException>();
        badName.Should().Throw<FormatException>();
    }

    private static V1.ItemMetadata Image(string location, bool isRemote) =>
        new() { Images = { new V1.Image { Type = V1.ImageType.Primary, Location = location, IsRemote = isRemote } } };

    private static V1.ItemIdentity Nest(V1.ItemIdentity item, int depth)
    {
        var current = item;
        for (var level = 0; level < depth; level++)
        {
            current = new V1.ItemIdentity { Kind = "movie", Title = $"Parent {level}", Parent = current };
        }

        return current;
    }
}
