// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;

namespace Stratos.Core.Tests.Items;

/// <summary>Tests for the rules of <see cref="ContentRating"/>.</summary>
public sealed class ContentRatingTests
{
    /// <summary>Verifies that a rating keeps its values, with the country in upper case and the certification trimmed.</summary>
    [Fact]
    public void Create_ValidValues_NormalizesCountryAndCertification()
    {
        // Act
        var rating = ContentRating.Create("de", " FSK 12 ", 12).Value;

        // Assert
        rating.Country.Should().Be("DE");
        rating.Certification.Should().Be("FSK 12");
        rating.MinimumAge.Should().Be(12);
    }

    /// <summary>Verifies that a certification without an age (refused, unknown label) is allowed.</summary>
    [Fact]
    public void Create_NoMinimumAge_ReturnsRatingWithoutAge()
    {
        // Act
        var rating = ContentRating.Create("AU", "RC", null).Value;

        // Assert
        rating.MinimumAge.Should().BeNull();
    }

    /// <summary>Verifies that the country must be a two-letter code.</summary>
    /// <param name="country">A missing or malformed country code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("D")]
    [InlineData("DEU")]
    [InlineData("D1")]
    public void Create_InvalidCountry_ReturnsRatingCountryInvalid(string? country)
    {
        // Act
        var result = ContentRating.Create(country, "PG", 0);

        // Assert
        result.Error.Should().Be(MediaItemErrors.RatingCountryInvalid);
    }

    /// <summary>Verifies that the certification must be a short, clean text.</summary>
    /// <param name="certification">A missing, blank, or over-long certification.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("123456789012345678901234567890123")]
    public void Create_InvalidCertification_ReturnsRatingCertificationInvalid(string? certification)
    {
        // Act
        var result = ContentRating.Create("US", certification, 0);

        // Assert
        result.Error.Should().Be(MediaItemErrors.RatingCertificationInvalid);
    }

    /// <summary>Verifies the range of the minimum age: 0 and the maximum pass, anything outside fails.</summary>
    /// <param name="minimumAge">The age to check.</param>
    /// <param name="isValid">Whether the age is inside the range.</param>
    [Theory]
    [InlineData(0, true)]
    [InlineData(ContentRating.MaxMinimumAge, true)]
    [InlineData(-1, false)]
    [InlineData(ContentRating.MaxMinimumAge + 1, false)]
    public void Create_MinimumAgeAtBoundaries_AcceptsOnlyTheRange(int minimumAge, bool isValid)
    {
        // Act
        var result = ContentRating.Create("US", "X", minimumAge);

        // Assert
        result.IsSuccess.Should().Be(isValid);
        if (!isValid)
        {
            result.Error.Should().Be(MediaItemErrors.RatingMinimumAgeInvalid);
        }
    }

    /// <summary>Verifies that ratings compare by value.</summary>
    [Fact]
    public void Equals_SameContent_IsEqual()
    {
        // Assert
        Samples.Rating("US", "PG-13", 13).Should().Be(Samples.Rating("us", "PG-13", 13));
        Samples.Rating("US", "PG-13", 13).Should().NotBe(Samples.Rating("US", "R", 17));
    }
}
