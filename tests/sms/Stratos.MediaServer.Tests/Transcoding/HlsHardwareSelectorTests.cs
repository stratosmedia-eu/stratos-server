// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Hls;
using Stratos.MediaServer.Transcoding;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Transcoding;

/// <summary>Verifies which GPU an HLS run encodes on, chosen from the probe's matrix.</summary>
public sealed class HlsHardwareSelectorTests
{
    private const string Node = "/dev/dri/renderD128";

    /// <summary>Verifies that a software-only matrix selects no GPU.</summary>
    [Fact]
    public void Select_SoftwareOnly_ReturnsNull()
    {
        // Arrange
        var matrix = new TranscodingCapabilitiesDto([new TranscodingBackendDto("software", ["h264"], ["h264"])]);

        // Act & Assert
        HlsHardwareSelector.Select(matrix, Node, "h264", 8).Should().BeNull();
    }

    /// <summary>Verifies that VA-API wins over QSV and that GPU decode needs the source codec in the decode list.</summary>
    /// <param name="codec">The source codec.</param>
    /// <param name="bitDepth">The source bit depth.</param>
    /// <param name="expectedDecode">Whether the GPU decodes it.</param>
    [Theory]
    [InlineData("hevc", 8, true)]
    [InlineData("hevc", 10, false)]
    [InlineData("h264", 8, true)]
    [InlineData("av1", 8, false)]
    [InlineData(null, null, false)]
    public void Select_VaapiAndQsv_PrefersVaapiAndDecodesWhatItCan(string? codec, int? bitDepth, bool expectedDecode)
    {
        // Arrange
        var matrix = new TranscodingCapabilitiesDto(
        [
            new TranscodingBackendDto("software", ["h264"], ["h264"]),
            new TranscodingBackendDto("qsv", ["h264"], ["h264"]),
            new TranscodingBackendDto("vaapi", ["h264", "hevc"], ["h264", "hevc"]),
        ]);

        // Act
        var hardware = HlsHardwareSelector.Select(matrix, Node, codec, bitDepth);

        // Assert
        hardware.Should().Be(new HlsHardware(HlsHardwareBackend.Vaapi, Node, expectedDecode));
    }

    /// <summary>Verifies that QSV is used when VA-API did not pass, always with CPU decode, and that a backend without H.264 encode is skipped.</summary>
    [Fact]
    public void Select_OnlyQsvEncodes_UsesQsvWithoutGpuDecode()
    {
        // Arrange
        var matrix = new TranscodingCapabilitiesDto(
        [
            new TranscodingBackendDto("vaapi", ["h264"], ["hevc"]),
            new TranscodingBackendDto("qsv", ["h264"], ["h264", "hevc"]),
        ]);

        // Act & Assert
        HlsHardwareSelector.Select(matrix, null, "h264", 8).Should().Be(new HlsHardware(HlsHardwareBackend.Qsv, null, false));
    }
}
