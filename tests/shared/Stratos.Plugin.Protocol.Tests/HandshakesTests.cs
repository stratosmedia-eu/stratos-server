// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Google.Protobuf;
using Stratos.Plugin.Protocol.V1;

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>Tests the negotiation of protocol versions and capabilities.</summary>
public sealed class HandshakesTests
{
    /// <summary>Verifies that the newest common version and, per capability, the newest offered version the worker implements are chosen.</summary>
    [Fact]
    public void Answer_SeveralVersions_ChoosesTheNewestCommon()
    {
        // Arrange
        var request = Request([2, 1], ("stratos.metadata.provider", 1), ("stratos.metadata.provider", 2), ("stratos.video.enricher", 1), ("other.thing", 1));
        Capability[] implemented = [Of("stratos.metadata.provider", 1), Of("stratos.metadata.provider", 2), Of("stratos.video.enricher", 3)];

        // Act
        var answer = Handshakes.Answer(request, "sample", "1.0.0", [1, 2, 3], implemented);

        // Assert
        answer!.ProtocolVersion.Should().Be(2);
        answer.Capabilities.Should().Equal(Of("stratos.metadata.provider", 2));
        Handshakes.Check(request, answer).Should().BeNull();
    }

    /// <summary>Verifies that no common protocol version gives no answer.</summary>
    [Fact]
    public void Answer_NoCommonVersion_ReturnsNull()
    {
        // Act
        var answer = Handshakes.Answer(Request([5]), "sample", "1.0.0", [1], []);

        // Assert
        answer.Should().BeNull();
    }

    /// <summary>Verifies each rule a host checks in a worker's answer.</summary>
    /// <param name="scenario">What is wrong with the answer.</param>
    [Theory]
    [InlineData("versionNotOffered")]
    [InlineData("badPluginId")]
    [InlineData("badPluginVersion")]
    [InlineData("capabilityTwice")]
    [InlineData("capabilityNotOffered")]
    public void Check_BrokenAnswer_NamesTheRule(string scenario)
    {
        // Arrange
        var request = Request([1], ("stratos.metadata.provider", 1), ("stratos.metadata.provider", 2));
        var answer = new HandshakeResponse { ProtocolVersion = 1, PluginId = "sample", PluginVersion = "1.0.0" };
        switch (scenario)
        {
            case "versionNotOffered": answer.ProtocolVersion = 2; break;
            case "badPluginId": answer.PluginId = "Sample Plugin"; break;
            case "badPluginVersion": answer.PluginVersion = "one"; break;
            case "capabilityTwice": answer.Capabilities.Add([Of("stratos.metadata.provider", 1), Of("stratos.metadata.provider", 2)]); break;
            case "capabilityNotOffered": answer.Capabilities.Add(Of("stratos.video.enricher", 1)); break;
        }

        // Act
        var broken = Handshakes.Check(request, answer);

        // Assert
        broken.Should().NotBeNull();
    }

    /// <summary>Verifies that a host also checks the worker is the installed plugin: its manifest's identifier and version.</summary>
    [Fact]
    public void Check_WithManifest_RefusesAnotherIdentity()
    {
        // Arrange
        var request = Request([1]);
        var answer = new HandshakeResponse { ProtocolVersion = 1, PluginId = "tmdb_extra", PluginVersion = "1.0.0" };

        // Act + Assert
        Handshakes.Check(request, answer, "tmdb_extra", "1.0.0").Should().BeNull();
        Handshakes.Check(request, answer, "acme_tags", "1.0.0").Should().NotBeNull();
        Handshakes.Check(request, answer, "tmdb_extra", "1.0.1").Should().NotBeNull();
    }

    /// <summary>Verifies that an echoed capability matches by name and version even when it carries fields this host does not know.</summary>
    [Fact]
    public void Check_CapabilityWithUnknownFields_StillMatches()
    {
        // Arrange
        var request = Request([1], ("stratos.metadata.provider", 1));
        var echoed = Capability.Parser.ParseFrom([.. Of("stratos.metadata.provider", 1).ToByteArray(), 0x7A, 0x01, 0x78]);
        var answer = new HandshakeResponse { ProtocolVersion = 1, PluginId = "sample", PluginVersion = "1.0.0", Capabilities = { echoed } };

        // Act
        var broken = Handshakes.Check(request, answer);

        // Assert
        echoed.Equals(Of("stratos.metadata.provider", 1)).Should().BeFalse("the echo carries an unknown field 15");
        broken.Should().BeNull();
    }

    /// <summary>Verifies the form of capability names: lowercase words separated by dots.</summary>
    /// <param name="name">The name.</param>
    /// <param name="valid">Whether it is valid.</param>
    [Theory]
    [InlineData("stratos.metadata.provider", true)]
    [InlineData("acme.subtitles_v2", true)]
    [InlineData("Stratos.Metadata", false)]
    [InlineData("stratos..metadata", false)]
    [InlineData(".stratos", false)]
    [InlineData("stratos.1metadata", false)]
    [InlineData("", false)]
    public void IsValidCapabilityName_Names_FollowTheForm(string name, bool valid)
    {
        // Act + Assert
        WorkerProtocol.IsValidCapabilityName(name).Should().Be(valid);
    }

    private static HandshakeRequest Request(uint[] versions, params (string Name, uint Version)[] offered)
    {
        var request = new HandshakeRequest { HostVersion = "1.0.0" };
        request.ProtocolVersions.Add(versions);
        request.Offered.Add(offered.Select(each => Of(each.Name, each.Version)));
        return request;
    }

    private static Capability Of(string name, uint version) => new() { Name = name, Version = version };
}
