// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>
/// Finds FFmpeg and ffprobe (configuration, <c>STRATOS_FFMPEG_PATH</c>, bundled directory, <c>jellyfin-ffmpeg</c>, <c>PATH</c>), proves
/// that both run with <c>-version</c>, and reads what the build can do.
/// </summary>
/// <param name="options">Where to look.</param>
/// <param name="runner">Starts the tools.</param>
/// <param name="environment">Reads an environment variable; <c>null</c> when it is not set. Replaceable in tests.</param>
/// <param name="fileExists">Tells whether a file exists. Replaceable in tests.</param>
/// <param name="baseDirectory">The application directory the default bundled directory sits in.</param>
internal sealed class FfmpegLocator(
    FfmpegOptions options,
    IToolRunner runner,
    Func<string, string?> environment,
    Func<string, bool> fileExists,
    string baseDirectory)
{
    /// <summary>Jellyfin's Debian and Ubuntu <c>jellyfin-ffmpeg</c> package directory (<c>debian/jellyfin-ffmpeg8.install</c>).</summary>
    internal const string LinuxJellyfinFfmpegDir = "/usr/lib/jellyfin-ffmpeg";

    /// <summary>Jellyfin's Windows installer directory (<c>jellyfin-server-windows/nsis/jellyfin.nsi</c>).</summary>
    internal const string WindowsJellyfinServerDir = @"C:\Program Files\Jellyfin\Server";

    /// <summary>Jellyfin's macOS release DMG app bundle directory (<c>jellyfin-server-macos</c>).</summary>
    internal const string MacJellyfinAppDir = "/Applications/Jellyfin.app/Contents/MacOS";

    /// <summary>Jellyfin's macOS Xcode archive app bundle directory (<c>jellyfin-server-macos</c>).</summary>
    internal const string MacJellyfinServerAppDir = "/Applications/Jellyfin Server.app/Contents/MacOS";

    private static readonly string Extension = OperatingSystem.IsWindows() ? ".exe" : string.Empty;

    /// <summary>Runs the discovery.</summary>
    /// <param name="cancellationToken">Token to cancel the discovery.</param>
    /// <returns>The result; a missing or broken FFmpeg is a result, not an exception.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<FfmpegDiscovery> DiscoverAsync(CancellationToken cancellationToken)
    {
        // Explicit places: when one is set, it is the only candidate. A typo must not silently pick another copy.
        if (!string.IsNullOrWhiteSpace(options.Path))
        {
            return await TryAsync("configuration", options.Path, cancellationToken).ConfigureAwait(false);
        }

        var fromEnvironment = environment(FfmpegOptions.EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return await TryAsync("environment", fromEnvironment, cancellationToken).ConfigureAwait(false);
        }

        var bundled = string.IsNullOrWhiteSpace(options.BundledDir) ? Path.Combine(baseDirectory, "ffmpeg") : options.BundledDir;
        if (fileExists(Path.Combine(bundled, "ffmpeg" + Extension)))
        {
            return await TryAsync("bundled", bundled, cancellationToken).ConfigureAwait(false);
        }

        var jellyfin = await TryJellyfinLocationsAsync(cancellationToken).ConfigureAwait(false);
        if (jellyfin is not null)
        {
            return jellyfin;
        }

        var onPath = FindOnPath("ffmpeg");
        if (onPath is not null)
        {
            return await TryAsync("path", onPath, cancellationToken).ConfigureAwait(false);
        }

        return new FfmpegDiscovery(
            FfmpegStatus.NotFound,
            $"FFmpeg was not found. Install it, put it on the PATH, or set {FfmpegOptions.EnvironmentVariable} or Ffmpeg:Path. Media is listed without probing until then.",
            null);
    }

    private async Task<FfmpegDiscovery?> TryJellyfinLocationsAsync(CancellationToken cancellationToken)
    {
        if (fileExists(Path.Combine(LinuxJellyfinFfmpegDir, "ffmpeg" + Extension)))
        {
            var discovery = await TryAsync("jellyfin-ffmpeg", LinuxJellyfinFfmpegDir, cancellationToken).ConfigureAwait(false);
            if (discovery.Status == FfmpegStatus.Available)
            {
                return discovery;
            }
        }

        if (fileExists(Path.Combine(WindowsJellyfinServerDir, "ffmpeg" + Extension)))
        {
            var discovery = await TryAsync("jellyfin-ffmpeg", WindowsJellyfinServerDir, cancellationToken).ConfigureAwait(false);
            if (discovery.Toolchain is { } toolchain && toolchain.Version.Contains("Jellyfin", StringComparison.OrdinalIgnoreCase))
            {
                return discovery;
            }
        }

        foreach (var macDir in new[] { MacJellyfinAppDir, MacJellyfinServerAppDir })
        {
            if (fileExists(Path.Combine(macDir, "ffmpeg" + Extension)))
            {
                var discovery = await TryAsync("jellyfin-ffmpeg", macDir, cancellationToken).ConfigureAwait(false);
                if (discovery.Status == FfmpegStatus.Available)
                {
                    return discovery;
                }
            }
        }

        return null;
    }

    private async Task<FfmpegDiscovery> TryAsync(string source, string location, CancellationToken cancellationToken)
    {
        // A location is the FFmpeg executable itself or the directory that holds both tools.
        var ffmpeg = location;
        var directory = Path.GetDirectoryName(location);
        if (!fileExists(location))
        {
            ffmpeg = Path.Combine(location, "ffmpeg" + Extension);
            directory = location;
        }

        var ffprobe = !string.IsNullOrWhiteSpace(options.ProbePath)
            ? options.ProbePath
            : directory is { Length: > 0 } ? Path.Combine(directory, "ffprobe" + Extension) : FindOnPath("ffprobe") ?? "ffprobe" + Extension;

        if (!fileExists(ffmpeg))
        {
            return Unusable($"FFmpeg ({source}) was not found at the configured location.");
        }

        if (!fileExists(ffprobe))
        {
            return Unusable($"ffprobe ({source}) was not found next to FFmpeg.");
        }

        var version = await ReadVersionAsync("ffmpeg", ffmpeg, cancellationToken).ConfigureAwait(false);
        if (version is null)
        {
            return Unusable($"The file at the FFmpeg location ({source}) does not run as FFmpeg.");
        }

        if (await ReadVersionAsync("ffprobe", ffprobe, cancellationToken).ConfigureAwait(false) is null)
        {
            return Unusable($"The file at the ffprobe location ({source}) does not run as ffprobe.");
        }

        var encoders = await RunListingAsync(ffmpeg, "-encoders", cancellationToken).ConfigureAwait(false);
        var decoders = await RunListingAsync(ffmpeg, "-decoders", cancellationToken).ConfigureAwait(false);
        var hwaccels = await RunListingAsync(ffmpeg, "-hwaccels", cancellationToken).ConfigureAwait(false);
        var capabilities = new FfmpegCapabilities(
            ToolOutputParser.ParseCodecNames(encoders),
            ToolOutputParser.ParseCodecNames(decoders),
            ToolOutputParser.ParseHwAccels(hwaccels));

        return new FfmpegDiscovery(
            FfmpegStatus.Available,
            $"FFmpeg {version} ({source}).",
            new FfmpegToolchain(ffmpeg, ffprobe, source, version, capabilities));
    }

    private async Task<string?> ReadVersionAsync(string tool, string executable, CancellationToken cancellationToken)
    {
        var output = await runner.RunAsync(executable, ["-version"], cancellationToken).ConfigureAwait(false);
        return output is { ExitCode: 0 } ? ToolOutputParser.ParseVersion(tool, output.StandardOutput) : null;
    }

    private async Task<string> RunListingAsync(string ffmpeg, string flag, CancellationToken cancellationToken)
    {
        var output = await runner.RunAsync(ffmpeg, ["-hide_banner", flag], cancellationToken).ConfigureAwait(false);
        return output is { ExitCode: 0 } ? output.StandardOutput : string.Empty;
    }

    private string? FindOnPath(string tool)
    {
        var path = environment("PATH");
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(directory, tool + Extension);
            if (fileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static FfmpegDiscovery Unusable(string message) => new(FfmpegStatus.Unusable, message, null);
}
