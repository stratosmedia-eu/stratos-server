// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Status;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Server;
using Stratos.MediaServer.Localization;

namespace Stratos.MediaServer.Tests.Status;

/// <summary>Tests the status access rule and the status page (ADM-04, D-30).</summary>
public sealed class StatusAccessTests
{
    /// <summary>
    /// Verifies the rule for every kind of caller and both switches.
    /// </summary>
    /// <param name="admin">Whether the caller is a server admin.</param>
    /// <param name="local">Whether the caller is on the home network.</param>
    /// <param name="counts">The home-network counts switch.</param>
    /// <param name="remote">The remote-access switch.</param>
    /// <param name="expected">The expected level.</param>
    [Theory]
    [InlineData(true, true, true, false, "Full")]
    [InlineData(true, true, false, false, "Full")]
    [InlineData(true, false, true, false, "Hidden")]
    [InlineData(true, false, true, true, "Full")]
    [InlineData(false, true, true, false, "Counts")]
    [InlineData(false, true, false, false, "Hidden")]
    [InlineData(false, false, true, true, "Hidden")]
    [InlineData(false, false, true, false, "Hidden")]
    public void Decide_CallerAndSwitches_GivesTheLevel(bool admin, bool local, bool counts, bool remote, string expected)
    {
        // Arrange
        var options = new StatusOptions { HomeNetworkCountsEnabled = counts, RemoteAccessEnabled = remote };

        // Act
        var level = StatusAccess.Decide(admin, local, options);

        // Assert
        level.ToString().Should().Be(expected);
    }

    /// <summary>Verifies the defaults: counts on the home network on, remote access off.</summary>
    [Fact]
    public void Options_Defaults_CountsOnRemoteOff()
    {
        var options = new StatusOptions();

        options.HomeNetworkCountsEnabled.Should().BeTrue();
        options.RemoteAccessEnabled.Should().BeFalse();
    }

    /// <summary>Verifies that the page is small, loads nothing from elsewhere, and encodes what comes from outside.</summary>
    [Fact]
    public void Render_FullStatus_IsSmallSelfContainedAndEncoded()
    {
        // Arrange
        var details = new ServerStatusDetailsDto("<1.0>", 120_000, [new StatusStreamDto(Guid.CreateVersion7(), PlayMethod.Transcode, ["<x>"])], [new StatusJobDto("scan", BackgroundJobState.Running)], [], 2_000_000_000, 3_000_000_000);
        var status = new ServerStatusDto(new StatusCountsDto(1, 1, 1, 2, 0, 0), details);

        // Act
        var catalogue = new MessageCatalogue();
        var html = StatusPage.Render(status, catalogue, "en");

        // Assert
        html.Length.Should().BeLessThan(20_000);
        html.Should().NotContain("http://").And.NotContain("https://").And.NotContain("<script");
        html.Should().Contain("&lt;1.0&gt;").And.Contain("&lt;x&gt;").And.NotContain("<1.0>");
        html.Should().Contain("Data free: 1.9 GB").And.Contain("Cache free: 2.8 GB");
    }

    /// <summary>Verifies that the counts-only page names nothing.</summary>
    [Fact]
    public void Render_CountsOnly_ShowsNoDetails()
    {
        var html = StatusPage.Render(new ServerStatusDto(new StatusCountsDto(3, 0, 0, 0, 0, 1)), new MessageCatalogue(), "en");

        html.Should().Contain("Streams").And.NotContain("Version");
    }

    /// <summary>Verifies that the requested catalogue supplies the page text.</summary>
    [Fact]
    public void Render_SpanishStatus_UsesLocalizedLabels()
    {
        var html = StatusPage.Render(new ServerStatusDto(new StatusCountsDto(3, 0, 0, 0, 0, 1)), new MessageCatalogue(), "es");

        html.Should().Contain("lang=es").And.Contain("Estado de Stratos").And.Contain("Reproducciones").And.NotContain("Streams");
    }

    /// <summary>Verifies that available free space can be read from the volume containing a real directory.</summary>
    [Fact]
    public void GetFreeBytes_TemporaryDirectory_ReturnsAvailableSpace()
    {
        var freeBytes = StatusQuery.GetFreeBytes(Path.GetTempPath());

        freeBytes.Should().NotBeNull().And.BeGreaterThan(0);
    }
}
