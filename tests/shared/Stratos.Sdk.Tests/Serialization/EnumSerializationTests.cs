// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;

namespace Stratos.Sdk.Tests.Serialization;

/// <summary>
/// Checks that the SDK enums serialize as camelCase strings with any serializer options.
/// </summary>
public sealed class EnumSerializationTests
{
    /// <summary>
    /// Verifies that every <see cref="MediaType"/> member is written as its camelCase name.
    /// </summary>
    /// <param name="value">The enum member to serialize.</param>
    /// <param name="expectedJson">The JSON text it must produce.</param>
    [Theory]
    [InlineData(MediaType.Video, "\"video\"")]
    [InlineData(MediaType.Music, "\"music\"")]
    [InlineData(MediaType.Audiobook, "\"audiobook\"")]
    [InlineData(MediaType.Podcast, "\"podcast\"")]
    [InlineData(MediaType.Ebook, "\"ebook\"")]
    [InlineData(MediaType.Comic, "\"comic\"")]
    public void Serialize_MediaType_WritesCamelCaseString(MediaType value, string expectedJson)
    {
        // Act
        var json = JsonSerializer.Serialize(value);

        // Assert
        json.Should().Be(expectedJson);
    }

    /// <summary>
    /// Verifies that every <see cref="ImageType"/> member is written as its camelCase name.
    /// </summary>
    /// <param name="value">The enum member to serialize.</param>
    /// <param name="expectedJson">The JSON text it must produce.</param>
    [Theory]
    [InlineData(ImageType.Primary, "\"primary\"")]
    [InlineData(ImageType.Backdrop, "\"backdrop\"")]
    [InlineData(ImageType.Logo, "\"logo\"")]
    [InlineData(ImageType.Thumb, "\"thumb\"")]
    public void Serialize_ImageType_WritesCamelCaseString(ImageType value, string expectedJson)
    {
        // Act
        var json = JsonSerializer.Serialize(value);

        // Assert
        json.Should().Be(expectedJson);
    }

    /// <summary>
    /// Verifies that every <see cref="UserRole"/> member is written as its camelCase name,
    /// including the two-word ones.
    /// </summary>
    /// <param name="value">The enum member to serialize.</param>
    /// <param name="expectedJson">The JSON text it must produce.</param>
    [Theory]
    [InlineData(UserRole.ServerAdmin, "\"serverAdmin\"")]
    [InlineData(UserRole.AccountAdmin, "\"accountAdmin\"")]
    [InlineData(UserRole.Viewer, "\"viewer\"")]
    public void Serialize_UserRole_WritesCamelCaseString(UserRole value, string expectedJson)
    {
        // Act
        var json = JsonSerializer.Serialize(value);

        // Assert
        json.Should().Be(expectedJson);
    }

    /// <summary>
    /// Verifies that every <see cref="Stratos.Sdk.Plugins.PluginKind"/> member is written as its camelCase name.
    /// </summary>
    /// <param name="value">The enum member to serialize.</param>
    /// <param name="expectedJson">The JSON text it must produce.</param>
    [Theory]
    [InlineData(Stratos.Sdk.Plugins.PluginKind.DomainProvider, "\"domainProvider\"")]
    [InlineData(Stratos.Sdk.Plugins.PluginKind.Extension, "\"extension\"")]
    public void Serialize_PluginKind_WritesCamelCaseString(Stratos.Sdk.Plugins.PluginKind value, string expectedJson)
    {
        // Act
        var json = JsonSerializer.Serialize(value);

        // Assert
        json.Should().Be(expectedJson);
    }

    /// <summary>
    /// Verifies that the six media types keep the names and order fixed by the project
    /// (<c>Ebook</c>, not <c>EBook</c>), with photos (the seventh, after v1, PHOTO-01) appended after them.
    /// </summary>
    [Fact]
    public void GetNames_MediaType_MatchesTheSixInOneListThenPhoto()
    {
        // Act
        var names = Enum.GetNames<MediaType>();

        // Assert
        names.Should().Equal("Video", "Music", "Audiobook", "Podcast", "Ebook", "Comic", "Photo");
    }

    /// <summary>
    /// Verifies that reading an enum ignores the case of the JSON string.
    /// </summary>
    /// <param name="json">The JSON text to read.</param>
    [Theory]
    [InlineData("\"serverAdmin\"")]
    [InlineData("\"ServerAdmin\"")]
    [InlineData("\"SERVERADMIN\"")]
    public void Deserialize_AnyCasing_ReturnsTheMember(string json)
    {
        // Act
        var role = JsonSerializer.Deserialize<UserRole>(json);

        // Assert
        role.Should().Be(UserRole.ServerAdmin);
    }

    /// <summary>
    /// Verifies that a number is rejected, because numeric enum values are not part of the contract.
    /// </summary>
    [Fact]
    public void Deserialize_Number_ThrowsJsonException()
    {
        // Act
        var act = () => JsonSerializer.Deserialize<MediaType>("1");

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>
    /// Verifies that a name that is not a member is rejected.
    /// </summary>
    [Fact]
    public void Deserialize_UnknownName_ThrowsJsonException()
    {
        // Act
        var act = () => JsonSerializer.Deserialize<MediaType>("\"hologram\"");

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>
    /// Verifies that a value outside the defined members is not written as a number.
    /// </summary>
    [Fact]
    public void Serialize_UndefinedValue_ThrowsJsonException()
    {
        // Arrange
        var undefined = (ImageType)999;

        // Act
        var act = () => JsonSerializer.Serialize(undefined);

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>
    /// Verifies that an enum used as a property is also written as a camelCase string.
    /// </summary>
    [Fact]
    public void Serialize_EnumProperty_WritesCamelCaseString()
    {
        // Arrange
        var holder = new Holder(MediaType.Audiobook);

        // Act
        var json = JsonSerializer.Serialize(holder);

        // Assert
        json.Should().Be("{\"Type\":\"audiobook\"}");
    }

    private sealed record Holder(MediaType Type);
}
