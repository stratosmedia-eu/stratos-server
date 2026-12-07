// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Ffmpeg;

namespace Stratos.MediaEngine.Tests.Ffmpeg;

/// <summary>Tests the search order and validation of FFmpeg discovery with a fake file system and fake tools.</summary>
public sealed class FfmpegLocatorTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ff-tests"));

    private readonly FakeToolRunner _runner = new();
    private readonly HashSet<string> _files = [];
    private readonly Dictionary<string, string> _variables = [];

    private static string In(string directory, string tool) => Path.Combine(Root, directory, FakeToolRunner.Exe(tool));

    /// <summary>Verifies that a directory in the configuration is used, found as <c>configuration</c>, with parsed capabilities.</summary>
    [Fact]
    public async Task DiscoverAsync_ConfiguredDirectory_ReturnsToolchainWithCapabilities()
    {
        // Arrange
        AddPair("configured");

        // Act
        var result = await Locator(new FfmpegOptions { Path = Path.Combine(Root, "configured") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Available);
        result.Toolchain!.Source.Should().Be("configuration");
        result.Toolchain.Version.Should().Be("6.1.1-3ubuntu5");
        result.Toolchain.FfprobePath.Should().Be(In("configured", "ffprobe"));
        result.Toolchain.Capabilities.CanEncode("libx264").Should().BeTrue();
        result.Toolchain.Capabilities.CanEncode("not_a_codec").Should().BeFalse();
        result.Toolchain.Capabilities.CanDecode("hevc").Should().BeTrue();
        result.Toolchain.Capabilities.HwAccels.Should().Contain("vaapi");
    }

    /// <summary>Verifies that the executable itself is accepted as the configured location.</summary>
    [Fact]
    public async Task DiscoverAsync_ConfiguredExecutable_UsesProbeNextToIt()
    {
        // Arrange
        AddPair("configured");

        // Act
        var result = await Locator(new FfmpegOptions { Path = In("configured", "ffmpeg") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Available);
        result.Toolchain!.FfprobePath.Should().Be(In("configured", "ffprobe"));
    }

    /// <summary>Verifies that a configured location that holds nothing is reported and does not fall back to the PATH.</summary>
    [Fact]
    public async Task DiscoverAsync_ConfiguredLocationMissing_IsUnusableAndSkipsPath()
    {
        // Arrange
        AddPair("onpath");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions { Path = Path.Combine(Root, "typo") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Unusable);
        result.Toolchain.Should().BeNull();
    }

    /// <summary>Verifies that the environment variable is used when the configuration is empty.</summary>
    [Fact]
    public async Task DiscoverAsync_EnvironmentVariable_BeatsBundledAndPath()
    {
        // Arrange
        AddPair("fromenv");
        AddPair("bundled");
        AddPair("onpath");
        _variables[FfmpegOptions.EnvironmentVariable] = Path.Combine(Root, "fromenv");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions { BundledDir = Path.Combine(Root, "bundled") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Toolchain!.Source.Should().Be("environment");
    }

    /// <summary>Verifies that the bundled directory beats the PATH.</summary>
    [Fact]
    public async Task DiscoverAsync_BundledDirectory_BeatsPath()
    {
        // Arrange
        AddPair("bundled");
        AddPair("onpath");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions { BundledDir = Path.Combine(Root, "bundled") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Toolchain!.Source.Should().Be("bundled");
    }

    /// <summary>Verifies that the PATH is searched last and its entries in order.</summary>
    [Fact]
    public async Task DiscoverAsync_OnlyOnPath_FindsItThere()
    {
        // Arrange
        AddPair("second");
        _variables["PATH"] = string.Join(Path.PathSeparator, Path.Combine(Root, "first"), Path.Combine(Root, "second"));

        // Act
        var result = await Locator(new FfmpegOptions()).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Toolchain!.Source.Should().Be("path");
        result.Toolchain.FfmpegPath.Should().Be(In("second", "ffmpeg"));
    }

    /// <summary>Verifies that no FFmpeg anywhere gives a not-found note that names how to fix it, and no exception.</summary>
    [Fact]
    public async Task DiscoverAsync_NothingFound_ReturnsNotFoundWithAdvice()
    {
        // Act
        var result = await Locator(new FfmpegOptions()).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.NotFound);
        result.Message.Should().Contain(FfmpegOptions.EnvironmentVariable).And.Contain("PATH");
        result.Toolchain.Should().BeNull();
    }

    /// <summary>Verifies that a file that does not answer <c>-version</c> as FFmpeg is rejected.</summary>
    [Fact]
    public async Task DiscoverAsync_FileIsNotFfmpeg_IsUnusable()
    {
        // Arrange
        _files.Add(In("fake", "ffmpeg"));
        _files.Add(In("fake", "ffprobe"));
        _runner.Add(In("fake", "ffmpeg"), "-version", 0, "hello from some other program");

        // Act
        var result = await Locator(new FfmpegOptions { Path = Path.Combine(Root, "fake") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Unusable);
    }

    /// <summary>Verifies that an FFmpeg without ffprobe next to it is rejected with a note about ffprobe.</summary>
    [Fact]
    public async Task DiscoverAsync_ProbeMissing_IsUnusable()
    {
        // Arrange
        AddPair("half");
        _files.Remove(In("half", "ffprobe"));

        // Act
        var result = await Locator(new FfmpegOptions { Path = Path.Combine(Root, "half") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Unusable);
        result.Message.Should().Contain("ffprobe");
    }

    /// <summary>Verifies that a file that cannot be started (permissions) is unusable instead of throwing.</summary>
    [Fact]
    public async Task DiscoverAsync_ProcessCannotStart_IsUnusable()
    {
        // Arrange
        _files.Add(In("locked", "ffmpeg"));
        _files.Add(In("locked", "ffprobe"));
        _runner.Add(In("locked", "ffmpeg"), "-version", 0, null);

        // Act
        var result = await Locator(new FfmpegOptions { Path = Path.Combine(Root, "locked") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Unusable);
    }

    /// <summary>Verifies that a failing capability listing leaves the capability empty instead of failing discovery.</summary>
    [Fact]
    public async Task DiscoverAsync_EncoderListingFails_StillAvailableWithoutEncoders()
    {
        // Arrange
        AddPair("odd");
        _runner.Add(In("odd", "ffmpeg"), "-hide_banner -encoders", 1, "error");

        // Act
        var result = await Locator(new FfmpegOptions { Path = Path.Combine(Root, "odd") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Available);
        result.Toolchain!.Capabilities.Encoders.Should().BeEmpty();
        result.Toolchain.Capabilities.Decoders.Should().NotBeEmpty();
    }

    /// <summary>Verifies that the provider runs the discovery once and returns the cached result afterwards.</summary>
    [Fact]
    public async Task GetAsync_CalledTwice_RunsDiscoveryOnce()
    {
        // Arrange
        AddPair("configured");
        var provider = new FfmpegProvider(Locator(new FfmpegOptions { Path = Path.Combine(Root, "configured") }));

        // Act
        var first = await provider.GetAsync(TestContext.Current.CancellationToken);
        var runsAfterFirst = _runner.Runs;
        var second = await provider.GetAsync(TestContext.Current.CancellationToken);

        // Assert
        second.Should().BeSameAs(first);
        _runner.Runs.Should().Be(runsAfterFirst).And.Be(5);
    }

    /// <summary>Verifies that the bundled directory beats jellyfin-ffmpeg and the PATH.</summary>
    [Fact]
    public async Task DiscoverAsync_BundledDirectory_BeatsJellyfinAndPath()
    {
        // Arrange
        AddPair("bundled");
        AddPairAt(FfmpegLocator.LinuxJellyfinFfmpegDir);
        AddPair("onpath");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions { BundledDir = Path.Combine(Root, "bundled") }).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Toolchain!.Source.Should().Be("bundled");
    }

    /// <summary>Verifies that Linux <c>/usr/lib/jellyfin-ffmpeg</c> is found before the PATH.</summary>
    [Fact]
    public async Task DiscoverAsync_LinuxJellyfinFfmpeg_BeatsPath()
    {
        // Arrange
        AddPairAt(FfmpegLocator.LinuxJellyfinFfmpegDir, "ffmpeg version 8.1.3-Jellyfin Copyright (c) 2000-2026 the FFmpeg developers");
        AddPair("onpath");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions()).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Available);
        result.Toolchain!.Source.Should().Be("jellyfin-ffmpeg");
        result.Toolchain.Version.Should().Be("8.1.3-Jellyfin");
        result.Toolchain.FfmpegPath.Should().Be(Path.Combine(FfmpegLocator.LinuxJellyfinFfmpegDir, FakeToolRunner.Exe("ffmpeg")));
    }

    /// <summary>Verifies that Windows <c>C:\Program Files\Jellyfin\Server</c> is used when its <c>ffmpeg.exe</c> reports a Jellyfin build.</summary>
    [Fact]
    public async Task DiscoverAsync_WindowsJellyfinServerWithJellyfinVersion_BeatsPath()
    {
        // Arrange
        AddPairAt(FfmpegLocator.WindowsJellyfinServerDir, "ffmpeg version 8.1.3-Jellyfin Copyright (c) 2000-2026 the FFmpeg developers");
        AddPair("onpath");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions()).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Available);
        result.Toolchain!.Source.Should().Be("jellyfin-ffmpeg");
        result.Toolchain.Version.Should().Be("8.1.3-Jellyfin");
        result.Toolchain.FfmpegPath.Should().Be(Path.Combine(FfmpegLocator.WindowsJellyfinServerDir, FakeToolRunner.Exe("ffmpeg")));
    }

    /// <summary>Verifies that Windows <c>C:\Program Files\Jellyfin\Server</c> is skipped when its <c>-version</c> text is not <c>jellyfin-ffmpeg</c>.</summary>
    [Fact]
    public async Task DiscoverAsync_WindowsJellyfinServerWithNonJellyfinFfmpeg_FallsBackToPath()
    {
        // Arrange
        AddPairAt(FfmpegLocator.WindowsJellyfinServerDir, "ffmpeg version 7.0.2-essentials_build-www.gyan.dev Copyright (c) 2000-2024 the FFmpeg developers");
        AddPair("onpath");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions()).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Available);
        result.Toolchain!.Source.Should().Be("path");
        result.Toolchain.FfmpegPath.Should().Be(In("onpath", "ffmpeg"));
    }

    /// <summary>Verifies that macOS <c>/Applications/Jellyfin.app/Contents/MacOS</c> is found before the PATH.</summary>
    [Fact]
    public async Task DiscoverAsync_MacJellyfinApp_BeatsPath()
    {
        // Arrange
        AddPairAt(FfmpegLocator.MacJellyfinAppDir, "ffmpeg version 8.1.3-Jellyfin Copyright (c) 2000-2026 the FFmpeg developers");
        AddPair("onpath");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions()).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Available);
        result.Toolchain!.Source.Should().Be("jellyfin-ffmpeg");
        result.Toolchain.FfmpegPath.Should().Be(Path.Combine(FfmpegLocator.MacJellyfinAppDir, FakeToolRunner.Exe("ffmpeg")));
    }

    /// <summary>Verifies that macOS <c>/Applications/Jellyfin Server.app/Contents/MacOS</c> is found before the PATH.</summary>
    [Fact]
    public async Task DiscoverAsync_MacJellyfinServerApp_BeatsPath()
    {
        // Arrange
        AddPairAt(FfmpegLocator.MacJellyfinServerAppDir, "ffmpeg version 8.1.3-Jellyfin Copyright (c) 2000-2026 the FFmpeg developers");
        AddPair("onpath");
        _variables["PATH"] = Path.Combine(Root, "onpath");

        // Act
        var result = await Locator(new FfmpegOptions()).DiscoverAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(FfmpegStatus.Available);
        result.Toolchain!.Source.Should().Be("jellyfin-ffmpeg");
        result.Toolchain.FfmpegPath.Should().Be(Path.Combine(FfmpegLocator.MacJellyfinServerAppDir, FakeToolRunner.Exe("ffmpeg")));
    }

    /// <summary>Verifies that <c>scripts/ffmpeg/version.txt</c> defines the pinned version and SHA-256 digests, matching the <c>Dockerfile</c>.</summary>
    [Fact]
    public void VersionPin_ScriptsFfmpegVersionTxt_DefinesVersionAndChecksumsMatchingDockerfile()
    {
        // Arrange
        var repoRoot = FindRepoRoot();
        var versionFile = Path.Combine(repoRoot, "scripts", "ffmpeg", "version.txt");
        var dockerfile = Path.Combine(repoRoot, "Dockerfile");

        // Act
        var entries = File.ReadAllLines(versionFile)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);
        var dockerfileText = File.ReadAllText(dockerfile);

        // Assert
        entries.Should().ContainKey("JELLYFIN_FFMPEG_VERSION").WhoseValue.Should().NotBeNullOrWhiteSpace();
        entries.Should().ContainKey("SHA256_LINUX64").WhoseValue.Should().HaveLength(64);
        entries.Should().ContainKey("SHA256_LINUXARM64").WhoseValue.Should().HaveLength(64);
        entries.Should().ContainKey("SHA256_MAC64").WhoseValue.Should().HaveLength(64);
        entries.Should().ContainKey("SHA256_MACARM64").WhoseValue.Should().HaveLength(64);
        entries.Should().ContainKey("SHA256_WIN64").WhoseValue.Should().HaveLength(64);
        dockerfileText.Should().Contain($"ARG JELLYFIN_FFMPEG_VERSION={entries["JELLYFIN_FFMPEG_VERSION"]}");
        dockerfileText.Should().Contain(entries["SHA256_LINUX64"]);
        dockerfileText.Should().Contain(entries["SHA256_LINUXARM64"]);
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Stratos.Sms.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root containing Stratos.Sms.slnx was not found.");
    }

    private void AddPair(string directory) => AddPairAt(Path.Combine(Root, directory));

    private void AddPairAt(string directoryPath, string? ffmpegVersionLine = null)
    {
        var ffmpeg = Path.Combine(directoryPath, FakeToolRunner.Exe("ffmpeg"));
        var ffprobe = Path.Combine(directoryPath, FakeToolRunner.Exe("ffprobe"));
        _files.Add(ffmpeg);
        _files.Add(ffprobe);
        _runner.AddWorkingPair(ffmpeg, ffprobe);
        if (ffmpegVersionLine is not null)
        {
            _runner.Add(ffmpeg, "-version", 0, ffmpegVersionLine);
        }
    }

    private FfmpegLocator Locator(FfmpegOptions options) => new(
        options,
        _runner,
        name => _variables.GetValueOrDefault(name),
        _files.Contains,
        Path.Combine(Root, "app"));
}
