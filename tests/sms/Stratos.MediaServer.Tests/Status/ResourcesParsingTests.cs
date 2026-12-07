// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Status;

namespace Stratos.MediaServer.Tests.Status;

/// <summary>Tests the parsers of processor, memory, bandwidth and graphics card readings (SSM-10.2), on recorded output.</summary>
public sealed class ResourcesParsingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stratos-gpu-" + Guid.NewGuid().ToString("N"));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Removes the fake sysfs folder.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>Verifies that busy and total jiffies come from the first line of /proc/stat, without idle and iowait.</summary>
    [Fact]
    public void ParseProcStat_RecordedLine_GivesBusyAndTotal()
    {
        // Arrange
        const string text = "cpu  4705 150 1120 16250 520 30 45 0 0 0\ncpu0 1175 37 280 4062 130 7 11 0 0 0\nintr 1462898\n";

        // Act
        var parsed = HostResources.ParseProcStat(text);

        // Assert
        parsed!.Value.Busy.Should().Be(4705 + 150 + 1120 + 30 + 45);
        parsed.Value.Total.Should().Be(4705 + 150 + 1120 + 16250 + 520 + 30 + 45);
    }

    /// <summary>Verifies that text which is not a cpu line gives nothing.</summary>
    [Fact]
    public void ParseProcStat_NotACpuLine_GivesNull() => HostResources.ParseProcStat("intr 1 2 3 4 5\n").Should().BeNull();

    /// <summary>Verifies that total and used memory come from MemTotal and MemAvailable.</summary>
    [Fact]
    public void ParseMeminfo_RecordedFile_GivesTotalAndUsed()
    {
        // Arrange
        const string text = "MemTotal:       16384000 kB\nMemFree:         1000000 kB\nMemAvailable:    8192000 kB\nBuffers:          100 kB\n";

        // Act
        var parsed = HostResources.ParseMeminfo(text);

        // Assert
        parsed.Should().Be((16384000L * 1024, 8192000L * 1024));
    }

    /// <summary>Verifies that "max" in the cgroup limit means no limit.</summary>
    [Fact]
    public void ParseCgroupLimit_MaxAndNumber_NullAndBytes()
    {
        HostResources.ParseCgroupLimit("max\n").Should().BeNull();
        HostResources.ParseCgroupLimit("2147483648\n").Should().Be(2147483648);
    }

    /// <summary>Verifies the NVIDIA reading: megabytes become bytes and [N/A] fields are left out.</summary>
    [Fact]
    public void ParseNvidiaSmi_RecordedOutput_GivesCards()
    {
        // Arrange
        const string output = "NVIDIA GeForce RTX 3060, 12, 812, 12288, 5, 0\nNVIDIA T400 4GB, 3, 100, 4096, [N/A], [N/A]\n";

        // Act
        var cards = GpuProbe.ParseNvidiaSmi(output);

        // Assert
        cards.Should().HaveCount(2);
        cards[0].Should().BeEquivalentTo(new Stratos.Sdk.Server.ResourceGpuDto("nvidia", "NVIDIA GeForce RTX 3060", 12, 812L * 1024 * 1024, 12288L * 1024 * 1024, 5, 0));
        cards[1].EncoderPercent.Should().BeNull();
        cards[1].DecoderPercent.Should().BeNull();
    }

    /// <summary>Verifies the Intel reading takes the last busy values of the render and video engines.</summary>
    [Fact]
    public void ParseIntelGpuTop_RecordedOutput_GivesRenderAndVideo()
    {
        // Arrange
        const string output = """
            [
            {"engines": {"Render/3D/0": {"busy": 0.00, "sema": 0.00, "wait": 0.00, "unit": "%"}, "Video/0": {"busy": 0.00, "unit": "%"}}},
            {"engines": {"Render/3D/0": {"busy": 14.50, "sema": 0.00, "wait": 0.00, "unit": "%"}, "Blitter/0": {"busy": 0.00, "unit": "%"}, "Video/0": {"busy": 62.25, "unit": "%"}, "VideoEnhance/0": {"busy": 0.00, "unit": "%"}}}
            ]
            """;

        // Act
        var card = GpuProbe.ParseIntelGpuTop(output);

        // Assert
        card.Should().NotBeNull();
        card!.Vendor.Should().Be("intel");
        card.LoadPercent.Should().Be(14.5);
        card.EncoderPercent.Should().Be(62.25);
        card.DecoderPercent.Should().Be(62.25);
        GpuProbe.ParseIntelGpuTop("[]").Should().BeNull();
    }

    /// <summary>Verifies that an AMD card is read from sysfs files, and an NVIDIA one from the tool, with the reading cached for the interval.</summary>
    [Fact]
    public async Task ReadAsync_AmdSysfsAndNvidiaTool_ListsBothAndCaches()
    {
        // Arrange
        var device = Path.Combine(_root, "card0", "device");
        Directory.CreateDirectory(device);
        await File.WriteAllTextAsync(Path.Combine(device, "vendor"), "0x1002\n", Cancel);
        await File.WriteAllTextAsync(Path.Combine(device, "gpu_busy_percent"), "37\n", Cancel);
        await File.WriteAllTextAsync(Path.Combine(device, "mem_info_vram_used"), "1073741824\n", Cancel);
        await File.WriteAllTextAsync(Path.Combine(device, "mem_info_vram_total"), "8589934592\n", Cancel);
        var runs = 0;
        var clock = new Stratos.MediaServer.Tests.Identity.ManualTimeProvider(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));
        using var probe = new GpuProbe(clock, _root, (program, _, _) =>
        {
            runs++;
            return Task.FromResult(program == "nvidia-smi" ? "NVIDIA T400, 1, 10, 4096, 0, 0\n" : null);
        });

        // Act
        var first = await probe.ReadAsync(Cancel);
        var second = await probe.ReadAsync(Cancel);

        // Assert
        first.Select(each => each.Vendor).Should().Equal("nvidia", "amd");
        first[1].LoadPercent.Should().Be(37);
        first[1].MemoryUsedBytes.Should().Be(1073741824);
        first[1].MemoryTotalBytes.Should().Be(8589934592);
        second.Should().BeSameAs(first);
        runs.Should().Be(1);
    }

    /// <summary>Verifies that a server with no tool and no card gives an empty list, not an error.</summary>
    [Fact]
    public async Task ReadAsync_NothingReadable_IsEmpty()
    {
        // Arrange
        using var probe = new GpuProbe(TimeProvider.System, _root, (_, _, _) => Task.FromResult<string?>(null));

        // Act
        var cards = await probe.ReadAsync(Cancel);

        // Assert
        cards.Should().BeEmpty();
    }

    /// <summary>Verifies that the meter reports the rate over its window and forgets old bytes.</summary>
    [Fact]
    public void BandwidthMeter_BytesInWindow_RateThenZero()
    {
        // Arrange
        var clock = new Stratos.MediaServer.Tests.Identity.ManualTimeProvider(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));
        var meter = new BandwidthMeter(clock);
        var session = Guid.CreateVersion7();

        // Act
        meter.RecordSession(session, 5_000_000);
        meter.RecordDirect(1_000_000);
        var now = meter.ForSession(session);
        var direct = meter.DirectBytesPerSecond();
        clock.Advance(TimeSpan.FromSeconds(11));
        var later = meter.ForSession(session);

        // Assert
        now.Should().Be((500_000L, 5_000_000L));
        direct.Should().Be(100_000);
        later.Should().Be((0L, 5_000_000L));
    }

    /// <summary>Verifies that counters of sessions that no longer exist are removed and live ones keep their totals (SECREVIEW L4).</summary>
    [Fact]
    public void BandwidthMeter_Retain_RemovesEndedSessions()
    {
        // Arrange
        var clock = new Stratos.MediaServer.Tests.Identity.ManualTimeProvider(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));
        var meter = new BandwidthMeter(clock);
        var live = Guid.CreateVersion7();
        var ended = Guid.CreateVersion7();
        meter.RecordSession(live, 1_000);
        meter.RecordSession(ended, 2_000);

        // Act
        var removed = meter.Retain(new HashSet<Guid> { live });

        // Assert
        removed.Should().Be(1);
        meter.ForSession(live).Total.Should().Be(1_000);
        meter.ForSession(ended).Should().Be((0L, 0L));
    }

    /// <summary>Verifies that a tool is looked up by name only in absolute folders, never as a path or in the working directory (SECREVIEW L5).</summary>
    [Fact]
    public void ResolveTool_NameWithFolderOrMissing_IsNull()
    {
        GpuProbe.ResolveTool("./nvidia-smi").Should().BeNull();
        GpuProbe.ResolveTool("../nvidia-smi").Should().BeNull();
        GpuProbe.ResolveTool("/usr/bin/ls").Should().BeNull();
        GpuProbe.ResolveTool("stratos-no-such-tool-" + Guid.CreateVersion7()).Should().BeNull();
    }
}
