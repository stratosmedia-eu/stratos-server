// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Abstractions.Tests.Metadata;

/// <summary>Tests the data types of the metadata contract.</summary>
public sealed class MetadataTypesTests
{
    /// <summary>Verifies that empty metadata has no value and empty, non-null lists.</summary>
    [Fact]
    public void ItemMetadata_Empty_HasNoValues()
    {
        // Act
        var metadata = ItemMetadata.Empty;

        // Assert
        metadata.Title.Should().BeNull();
        metadata.OriginalTitle.Should().BeNull();
        metadata.SortTitle.Should().BeNull();
        metadata.Overview.Should().BeNull();
        metadata.Tagline.Should().BeNull();
        metadata.Year.Should().BeNull();
        metadata.PremiereDate.Should().BeNull();
        metadata.RuntimeMs.Should().BeNull();
        metadata.CommunityRating.Should().BeNull();
        metadata.Genres.Should().BeEmpty();
        metadata.ContentRatings.Should().BeEmpty();
        metadata.Images.Should().BeEmpty();
        metadata.ExternalIds.Should().Be(ExternalIdsDto.Empty);
    }

    /// <summary>Verifies that a null assigned to a collection becomes the empty collection, so readers never check for null.</summary>
    [Fact]
    public void ItemMetadata_NullCollections_BecomeEmpty()
    {
        // Act
        var metadata = new ItemMetadata { Genres = null!, ContentRatings = null!, Images = null!, ExternalIds = null! };

        // Assert
        metadata.Genres.Should().BeEmpty();
        metadata.ContentRatings.Should().BeEmpty();
        metadata.Images.Should().BeEmpty();
        metadata.ExternalIds.Should().Be(ExternalIdsDto.Empty);
    }

    /// <summary>Verifies that an enricher's changed copy leaves the original untouched.</summary>
    [Fact]
    public void ItemMetadata_With_CreatesAChangedCopy()
    {
        // Arrange
        var original = new ItemMetadata
        {
            Title = "Dune",
            Tagline = "The sleeper must awaken.",
            Year = 2021,
            PremiereDate = new DateOnly(2021, 9, 15),
            RuntimeMs = 9_300_000,
            ContentRatings = [new MetadataContentRating("DE", "FSK 12", 12), new MetadataContentRating("XX", "Banned")],
            Images = [new MetadataImage(ImageType.Primary, "https://images.example/dune.jpg") { Language = "en", Width = 1000, Height = 1500 }],
        };

        // Act
        var enriched = original with { CommunityRating = 8.1 };

        // Assert
        original.CommunityRating.Should().BeNull();
        enriched.CommunityRating.Should().Be(8.1);
        enriched.Title.Should().Be("Dune");
        enriched.Tagline.Should().Be("The sleeper must awaken.");
        enriched.ContentRatings.Should().BeSameAs(original.ContentRatings);
        enriched.ContentRatings[1].MinimumAge.Should().BeNull();
        enriched.Images[0].IsRemote.Should().BeTrue();
    }

    /// <summary>Verifies that metadata discards non-finite and out-of-range community ratings.</summary>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1.0)]
    [InlineData(10.5)]
    public void ItemMetadata_InvalidCommunityRating_IsDiscarded(double rating)
    {
        // Act
        var metadata = new ItemMetadata { CommunityRating = rating };

        // Assert
        metadata.CommunityRating.Should().BeNull();
    }

    /// <summary>Verifies that an image in the library is marked as not remote.</summary>
    [Fact]
    public void MetadataImage_LocalFile_IsNotRemote()
    {
        // Act
        var image = new MetadataImage(ImageType.Backdrop, "Dune (2021)/fanart.jpg", IsRemote: false);

        // Assert
        image.IsRemote.Should().BeFalse();
        image.Location.Should().Be("Dune (2021)/fanart.jpg");
        image.Language.Should().BeNull();
    }

    /// <summary>Verifies the three outcomes of a lookup and what each carries.</summary>
    [Fact]
    public void MetadataResult_Factories_SetStatusAndPayload()
    {
        // Arrange
        var metadata = new ItemMetadata { Title = "Dune" };

        // Act
        var found = MetadataResult.Found(metadata);
        var notFound = MetadataResult.NotFound();
        var unavailable = MetadataResult.Unavailable("no API key configured");

        // Assert
        found.Should().BeEquivalentTo(new { Status = MetadataStatus.Found, IsFound = true, Metadata = metadata, Reason = (string?)null });
        notFound.Should().BeEquivalentTo(new { Status = MetadataStatus.NotFound, IsFound = false, Metadata = (ItemMetadata?)null, Reason = (string?)null });
        unavailable.Should().BeEquivalentTo(new { Status = MetadataStatus.Unavailable, IsFound = false, Metadata = (ItemMetadata?)null, Reason = "no API key configured" });
    }

    /// <summary>Verifies that "unavailable" needs a reason and "found" needs metadata.</summary>
    [Fact]
    public void MetadataResult_MissingPayload_Throws()
    {
        // Act
        var noReason = () => MetadataResult.Unavailable(" ");
        var noMetadata = () => MetadataResult.Found(null!);

        // Assert
        noReason.Should().Throw<ArgumentException>();
        noMetadata.Should().Throw<ArgumentNullException>();
    }

    /// <summary>Verifies the defaults of a request and that it keeps the file location for local providers.</summary>
    [Fact]
    public void MetadataRequest_Defaults_AreEnglishAndNoFile()
    {
        // Arrange
        var item = new ItemIdentity(ItemKind.Movie, "Dune");
        var rootId = Guid.CreateVersion7();

        // Act
        var plain = new MetadataRequest(item);
        var withFile = plain with { Language = "hr", RootId = rootId, Path = "Dune (2021)/Dune (2021).mkv" };

        // Assert
        plain.Language.Should().Be(MetadataRequest.DefaultLanguage).And.Be("en");
        plain.RootId.Should().BeNull();
        plain.Path.Should().BeNull();
        withFile.Should().BeEquivalentTo(new { Item = item, Language = "hr", RootId = (Guid?)rootId, Path = "Dune (2021)/Dune (2021).mkv" });
    }
}
