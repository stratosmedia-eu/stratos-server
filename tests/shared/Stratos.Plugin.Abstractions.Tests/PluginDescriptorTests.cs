// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Abstractions.Tests;

/// <summary>Tests the rules a <see cref="PluginDescriptor"/> enforces.</summary>
public sealed class PluginDescriptorTests
{
    /// <summary>Verifies that a valid descriptor keeps its values and trims the display name.</summary>
    [Fact]
    public void Constructor_ValidValues_KeepsThem()
    {
        // Act
        var descriptor = new PluginDescriptor("jellyfin_compat", "  Jellyfin compatibility ", "0.1.0", PluginKind.Extension);

        // Assert
        descriptor.Id.Should().Be("jellyfin_compat");
        descriptor.DisplayName.Should().Be("Jellyfin compatibility");
        descriptor.Version.Should().Be("0.1.0");
        descriptor.Kind.Should().Be(PluginKind.Extension);
        descriptor.MediaType.Should().BeNull();
        descriptor.EnabledByDefault.Should().BeTrue();
    }

    /// <summary>Verifies that a plugin can say it is off unless a server turns it on, and that this is part of its value.</summary>
    [Fact]
    public void EnabledByDefault_SetFalse_IsKeptAndCompared()
    {
        // Act
        var off = new PluginDescriptor("photos", "Photos", "0.1.0", PluginKind.DomainProvider, MediaType.Photo) { EnabledByDefault = false };
        var on = off with { EnabledByDefault = true };

        // Assert
        off.EnabledByDefault.Should().BeFalse();
        off.Should().NotBe(on);
    }

    /// <summary>Verifies that two descriptors with the same values are equal.</summary>
    [Fact]
    public void Equals_SameValues_IsTrue()
    {
        // Arrange
        var first = new PluginDescriptor("video", "Video", "1.0.0", PluginKind.DomainProvider, MediaType.Video);
        var second = new PluginDescriptor("video", "Video", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        // Assert
        first.Should().Be(second);
    }

    /// <summary>Verifies which strings are plugin identifiers.</summary>
    /// <param name="id">The candidate identifier.</param>
    /// <param name="expected">Whether it is valid.</param>
    [Theory]
    [InlineData("video", true)]
    [InlineData("jellyfin_compat", true)]
    [InlineData("a", true)]
    [InlineData("tmdb2", true)]
    [InlineData("a123456789012345678901234567890123456789", true)]
    [InlineData("a1234567890123456789012345678901234567890", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("Video", false)]
    [InlineData("1video", false)]
    [InlineData("_video", false)]
    [InlineData("jellyfin-compat", false)]
    [InlineData("acme.ratings", false)]
    [InlineData("video ", false)]
    [InlineData("video\n", false)]
    [InlineData("vidéo", false)]
    [InlineData("video;drop", false)]
    public void IsValidId_Candidate_IsJudged(string? id, bool expected)
    {
        // Act
        var valid = PluginDescriptor.IsValidId(id);

        // Assert
        valid.Should().Be(expected);
    }

    /// <summary>Verifies which strings are Semantic Versioning 2.0.0 versions.</summary>
    /// <param name="version">The candidate version.</param>
    /// <param name="expected">Whether it is valid.</param>
    [Theory]
    [InlineData("0.1.0", true)]
    [InlineData("10.20.30", true)]
    [InlineData("2.0.0-beta.1", true)]
    [InlineData("1.0.0+build.7", true)]
    [InlineData("1.0.0-rc.1+build.7", true)]
    [InlineData("1.0", false)]
    [InlineData("1.0.0.0", false)]
    [InlineData("01.0.0", false)]
    [InlineData("v1.0.0", false)]
    [InlineData("1.0.0-", false)]
    [InlineData("1.0.0\n", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidVersion_Candidate_IsJudged(string? version, bool expected)
    {
        // Act
        var valid = PluginDescriptor.IsValidVersion(version);

        // Assert
        valid.Should().Be(expected);
    }

    /// <summary>Verifies that a version longer than the limit is rejected even when its form is right.</summary>
    [Fact]
    public void IsValidVersion_TooLong_IsFalse()
    {
        // Arrange
        var version = "1.0.0-" + new string('a', PluginDescriptor.MaxVersionLength);

        // Act
        var valid = PluginDescriptor.IsValidVersion(version);

        // Assert
        valid.Should().BeFalse();
    }

    /// <summary>Verifies that each invalid value is rejected and the exception names the parameter.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="displayName">The display name.</param>
    /// <param name="version">The version.</param>
    /// <param name="parameter">The parameter the exception must name.</param>
    [Theory]
    [InlineData("Bad Id", "Name", "1.0.0", "id")]
    [InlineData("good", "   ", "1.0.0", "displayName")]
    [InlineData("good", "Name", "1.0", "version")]
    public void Constructor_InvalidValue_Throws(string id, string displayName, string version, string parameter)
    {
        // Act
        var act = () => new PluginDescriptor(id, displayName, version, PluginKind.Extension);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(parameter);
    }

    /// <summary>Verifies that a display name over the limit is rejected.</summary>
    [Fact]
    public void Constructor_DisplayNameTooLong_Throws()
    {
        // Arrange
        var name = new string('n', PluginDescriptor.MaxDisplayNameLength + 1);

        // Act
        var act = () => new PluginDescriptor("good", name, "1.0.0", PluginKind.Extension);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("displayName");
    }

    /// <summary>Verifies that a domain provider must name the media type it owns.</summary>
    [Fact]
    public void Constructor_DomainProviderWithoutMediaType_Throws()
    {
        // Act
        var act = () => new PluginDescriptor("video", "Video", "1.0.0", PluginKind.DomainProvider);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("mediaType");
    }

    /// <summary>Verifies that an extension may name the media type it adds to.</summary>
    [Fact]
    public void Constructor_ExtensionWithMediaType_KeepsIt()
    {
        // Act
        var descriptor = new PluginDescriptor("ratings", "Ratings", "1.0.0", PluginKind.Extension, MediaType.Audiobook);

        // Assert
        descriptor.MediaType.Should().Be(MediaType.Audiobook);
    }

    /// <summary>Verifies that enum values outside the defined ones are rejected.</summary>
    [Fact]
    public void Constructor_UndefinedEnumValues_Throw()
    {
        // Act
        var badKind = () => new PluginDescriptor("good", "Name", "1.0.0", (PluginKind)99);
        var badMediaType = () => new PluginDescriptor("good", "Name", "1.0.0", PluginKind.Extension, (MediaType)99);

        // Assert
        badKind.Should().Throw<ArgumentException>().WithParameterName("kind");
        badMediaType.Should().Throw<ArgumentException>().WithParameterName("mediaType");
    }
}
