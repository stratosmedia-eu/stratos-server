// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Sdk.Plugins;

namespace Stratos.Sdk.Tests.Plugins;

/// <summary>
/// Snapshot tests for the plugin list contracts.
/// </summary>
public sealed class PluginDtoTests
{
    /// <summary>
    /// Verifies the wire form of a domain provider with an extension in quarantine.
    /// </summary>
    [Fact]
    public void Serialize_PluginWithQuarantinedExtension_MatchesSnapshot()
    {
        // Arrange
        var plugin = new PluginDto(
            "video",
            "Video",
            "0.1.0",
            PluginKind.DomainProvider,
            PluginState.Enabled,
            [
                new ExtensionHealthDto(
                    "Stratos.Plugin.Video.Metadata.NfoEnricher",
                    ExtensionHealthState.Quarantined,
                    5,
                    new DateTimeOffset(2026, 10, 11, 8, 0, 0, TimeSpan.Zero),
                    new DateTimeOffset(2026, 10, 11, 8, 5, 0, TimeSpan.Zero)),
            ],
            MediaType.Video);

        // Assert
        JsonSnapshot.ShouldMatch(plugin, """
            {
              "id": "video",
              "displayName": "Video",
              "version": "0.1.0",
              "kind": "domainProvider",
              "state": "enabled",
              "unhealthyExtensions": [
                {
                  "extension": "Stratos.Plugin.Video.Metadata.NfoEnricher",
                  "state": "quarantined",
                  "consecutiveFailures": 5,
                  "quarantinedAt": "2026-10-11T08:00:00Z",
                  "retryAt": "2026-10-11T08:05:00Z"
                }
              ],
              "mediaType": "video"
            }
            """);
    }

    /// <summary>
    /// Verifies that an extension plugin without a media type and a failing extension leave out the absent fields.
    /// </summary>
    [Fact]
    public void Serialize_ExtensionPluginWithFailingExtension_OmitsAbsentFields()
    {
        // Arrange
        var plugin = new PluginDto(
            "jellyfin_compat",
            "Jellyfin-compatible API",
            "0.1.0",
            PluginKind.Extension,
            PluginState.Disabled,
            [new ExtensionHealthDto("Some.Extension", ExtensionHealthState.Failing, 2)]);

        // Assert
        JsonSnapshot.ShouldMatch(plugin, """
            {
              "id": "jellyfin_compat",
              "displayName": "Jellyfin-compatible API",
              "version": "0.1.0",
              "kind": "extension",
              "state": "disabled",
              "unhealthyExtensions": [
                { "extension": "Some.Extension", "state": "failing", "consecutiveFailures": 2 }
              ]
            }
            """);
    }

    /// <summary>
    /// Verifies that every <see cref="PluginState"/> member is written as its camelCase name.
    /// </summary>
    /// <param name="value">The enum member to serialize.</param>
    /// <param name="expectedJson">The JSON text it must produce.</param>
    [Theory]
    [InlineData(PluginState.Enabled, "\"enabled\"")]
    [InlineData(PluginState.Disabled, "\"disabled\"")]
    [InlineData(PluginState.Replaced, "\"replaced\"")]
    public void Serialize_PluginState_WritesCamelCaseString(PluginState value, string expectedJson)
    {
        // Act
        var json = JsonSerializer.Serialize(value);

        // Assert
        json.Should().Be(expectedJson);
    }

    /// <summary>
    /// Verifies that every <see cref="ExtensionHealthState"/> member is written as its camelCase name.
    /// </summary>
    /// <param name="value">The enum member to serialize.</param>
    /// <param name="expectedJson">The JSON text it must produce.</param>
    [Theory]
    [InlineData(ExtensionHealthState.Failing, "\"failing\"")]
    [InlineData(ExtensionHealthState.Quarantined, "\"quarantined\"")]
    [InlineData(ExtensionHealthState.Retrying, "\"retrying\"")]
    public void Serialize_ExtensionHealthState_WritesCamelCaseString(ExtensionHealthState value, string expectedJson)
    {
        // Act
        var json = JsonSerializer.Serialize(value);

        // Assert
        json.Should().Be(expectedJson);
    }
}
