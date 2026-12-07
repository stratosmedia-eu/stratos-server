// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Plugin.Abstractions.Manifests;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Abstractions.Tests.Manifests;

/// <summary>Tests the manifest of an external plugin (OOP-01.3).</summary>
public sealed class PluginManifestTests
{
    private static readonly PluginDescriptor _descriptor = new("acme_subtitles", "Acme subtitles", "2.1.0", PluginKind.Extension);

    /// <summary>Verifies that a valid manifest keeps its values, including a settings schema that outlives its document.</summary>
    [Fact]
    public void Create_ValidManifest_KeepsEveryValue()
    {
        // Arrange
        JsonElement schema;
        using (var document = JsonDocument.Parse("""{ "version": 1, "sections": [] }"""))
        {
            schema = document.RootElement;

            // Act
            var manifest = new PluginManifest(_descriptor, PluginRunsOn.Server | PluginRunsOn.Worker, "1.2.0", "plugins@acme.example", schema);

            // Assert (after the document is gone).
            document.Dispose();
            manifest.Descriptor.Should().Be(_descriptor);
            manifest.RunsOn.Should().Be(PluginRunsOn.Server | PluginRunsOn.Worker);
            manifest.MinHostVersion.Should().Be("1.2.0");
            manifest.MaintainerContact.Should().Be("plugins@acme.example");
            manifest.SettingsSchema!.Value.GetProperty("version").GetInt32().Should().Be(1);
            manifest.Price.Should().BeNull();
        }
    }

    /// <summary>Verifies that both kinds of maintainer contact are accepted, and nothing else.</summary>
    /// <param name="contact">The contact.</param>
    /// <param name="valid">Whether it is valid.</param>
    [Theory]
    [InlineData("plugins@acme.example", true)]
    [InlineData("https://acme.example/stratos", true)]
    [InlineData("http://acme.example/stratos", false)]
    [InlineData("https://user:secret@acme.example/stratos", false)]
    [InlineData("ftp://acme.example", false)]
    [InlineData("Acme <plugins@acme.example>", false)]
    [InlineData(" plugins@acme.example", false)]
    [InlineData("acme", false)]
    [InlineData("", false)]
    public void IsValidContact_Contacts_AreEmailOrHttps(string contact, bool valid)
    {
        // Act + Assert
        PluginManifest.IsValidContact(contact).Should().Be(valid);
    }

    /// <summary>Verifies each refused value, named by its parameter; a price is refused because every v1 plugin is free.</summary>
    /// <param name="scenario">What is wrong.</param>
    /// <param name="parameter">The parameter the exception names.</param>
    [Theory]
    [InlineData("runsNowhere", "runsOn")]
    [InlineData("runsOnUnknownRole", "runsOn")]
    [InlineData("minHostNotSemver", "minHostVersion")]
    [InlineData("contactInvalid", "maintainerContact")]
    [InlineData("schemaNotObject", "settingsSchema")]
    [InlineData("schemaTooLarge", "settingsSchema")]
    [InlineData("priced", "price")]
    public void Create_InvalidValue_IsRefused(string scenario, string parameter)
    {
        // Arrange
        var (runsOn, minHost, contact) = (PluginRunsOn.Server, "1.0.0", "https://acme.example");
        JsonElement? schema = null;
        PluginPrice? price = null;
        switch (scenario)
        {
            case "runsNowhere": runsOn = PluginRunsOn.None; break;
            case "runsOnUnknownRole": runsOn = (PluginRunsOn)4; break;
            case "minHostNotSemver": minHost = "1"; break;
            case "contactInvalid": contact = "nobody"; break;
            case "schemaNotObject": schema = JsonDocument.Parse("[]").RootElement; break;
            case "schemaTooLarge": schema = JsonDocument.Parse($"{{\"help\": \"{new string('a', PluginManifest.MaxSettingsSchemaLength)}\"}}").RootElement; break;
            case "priced": price = new PluginPrice(499, "EUR"); break;
        }

        // Act
        var act = () => new PluginManifest(_descriptor, runsOn, minHost, contact, schema, price);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(parameter);
    }
}
