// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;

namespace Stratos.Core.Tests.Items;

/// <summary>Tests for the rules of <see cref="ExternalIds"/>.</summary>
public sealed class ExternalIdsTests
{
    /// <summary>Verifies that valid pairs are kept, with values trimmed, and can be read by provider.</summary>
    [Fact]
    public void Create_ValidPairs_ReturnsThemByProvider()
    {
        // Act
        var ids = ExternalIds.Create([new("tmdb", " 603 "), new("imdb", "tt0133093"), new("scribe.v1", "abc")]).Value;

        // Assert
        ids.Values.Should().HaveCount(3);
        ids.Get("tmdb").Should().Be("603");
        ids.Get("imdb").Should().Be("tt0133093");
        ids.Get("scribe.v1").Should().Be("abc");
        ids.Get("tvdb").Should().BeNull();
    }

    /// <summary>Verifies that no pairs give the shared empty instance.</summary>
    [Fact]
    public void Create_NoPairs_ReturnsEmpty()
    {
        // Act
        var fromNull = ExternalIds.Create(null).Value;
        var fromEmpty = ExternalIds.Create([]).Value;

        // Assert
        fromNull.Should().BeSameAs(ExternalIds.Empty);
        fromEmpty.Should().BeSameAs(ExternalIds.Empty);
        ExternalIds.Empty.Values.Should().BeEmpty();
    }

    /// <summary>Verifies that a provider key must be lower case and start with a letter.</summary>
    /// <param name="provider">A missing or malformed provider key.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("TMDB")]
    [InlineData("1tmdb")]
    [InlineData("tm db")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefg")]
    public void Create_InvalidProvider_ReturnsExternalIdInvalid(string? provider)
    {
        // Act
        var result = ExternalIds.Create([new(provider!, "603")]);

        // Assert
        result.Error.Should().Be(MediaItemErrors.ExternalIdInvalid);
    }

    /// <summary>Verifies that a value must be a real, clean text.</summary>
    /// <param name="value">A missing, blank, or malformed value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("6\n03")]
    public void Create_InvalidValue_ReturnsExternalIdInvalid(string? value)
    {
        // Act
        var result = ExternalIds.Create([new("tmdb", value!)]);

        // Assert
        result.Error.Should().Be(MediaItemErrors.ExternalIdInvalid);
    }

    /// <summary>Verifies that a provider cannot appear twice.</summary>
    [Fact]
    public void Create_ProviderTwice_ReturnsExternalIdInvalid()
    {
        // Act
        var result = ExternalIds.Create([new("tmdb", "603"), new("tmdb", "604")]);

        // Assert
        result.Error.Should().Be(MediaItemErrors.ExternalIdInvalid);
    }

    /// <summary>Verifies that reading needs a provider key.</summary>
    [Fact]
    public void Get_NullProvider_Throws()
    {
        // Act
        var act = () => ExternalIds.Empty.Get(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>Verifies that two sets are equal when their content is, whatever the order of the pairs.</summary>
    [Fact]
    public void Equals_SameContentInAnyOrder_IsEqual()
    {
        // Arrange
        var first = ExternalIds.Create([new("tmdb", "603"), new("imdb", "tt0133093")]).Value;
        var second = ExternalIds.Create([new("imdb", "tt0133093"), new("tmdb", "603")]).Value;
        var otherValue = ExternalIds.Create([new("tmdb", "604"), new("imdb", "tt0133093")]).Value;
        var otherProvider = ExternalIds.Create([new("tvdb", "603"), new("imdb", "tt0133093")]).Value;
        var fewer = ExternalIds.Create([new("tmdb", "603")]).Value;

        // Assert
        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
        first.Should().NotBe(otherValue);
        first.Should().NotBe(otherProvider);
        first.Should().NotBe(fewer);
        first.Equals(null).Should().BeFalse();
    }
}
