// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Status;

/// <summary>
/// Reads graphics card use the cheap way per vendor (SSM-10.2), never through a vendor SDK: NVIDIA through the
/// <c>nvidia-smi</c> program, AMD through sysfs (<c>gpu_busy_percent</c>, VRAM files), Intel through
/// <c>intel_gpu_top</c> when it is installed. A server without a readable card gives an empty list, never an error.
/// The reading is cached for a few seconds, so many Dashboards cost one probe.
/// </summary>
/// <remarks>
/// The tools run as separate programs with fixed arguments and a short time limit; their output is only parsed. Intel's
/// video engine does both encoding and decoding, so its use is reported as both. Intel and AMD cards give no encoder and
/// decoder split of their own here, and Intel's memory is the system's, so those numbers are left out.
/// </remarks>
public sealed partial class GpuProbe : IDisposable
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(4);

    private readonly TimeProvider _time;
    private readonly string _sysfsRoot;
    private readonly Func<string, IReadOnlyList<string>, CancellationToken, Task<string?>> _run;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<ResourceGpuDto> _cached = [];
    private long _cachedAt;

    /// <summary>Initializes a new instance of the <see cref="GpuProbe"/> class that runs the real programs and reads the real sysfs.</summary>
    /// <param name="time">The clock.</param>
    public GpuProbe(TimeProvider time)
        : this(time, "/sys/class/drm", RunToolAsync)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GpuProbe"/> class with the file system and programs replaced (tests).</summary>
    /// <param name="time">The clock.</param>
    /// <param name="sysfsDrmRoot">The folder that holds <c>card0</c>, <c>card1</c>, …</param>
    /// <param name="run">Runs a program with arguments and gives its standard output, or <see langword="null"/> when it is missing or fails.</param>
    public GpuProbe(TimeProvider time, string sysfsDrmRoot, Func<string, IReadOnlyList<string>, CancellationToken, Task<string?>> run)
    {
        _time = time;
        _sysfsRoot = sysfsDrmRoot;
        _run = run;
    }

    /// <summary>Gets the graphics cards that could be read.</summary>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The cards; empty when there are none or none can be read.</returns>
    public async Task<IReadOnlyList<ResourceGpuDto>> ReadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cachedAt != 0 && _time.GetElapsedTime(_cachedAt) < CacheFor)
            {
                return _cached;
            }

            var cards = new List<ResourceGpuDto>();
            if (await _run("nvidia-smi", ["--query-gpu=name,utilization.gpu,memory.used,memory.total,utilization.encoder,utilization.decoder", "--format=csv,noheader,nounits"], cancellationToken).ConfigureAwait(false) is { } nvidia)
            {
                cards.AddRange(ParseNvidiaSmi(nvidia));
            }

            var intelSeen = false;
            foreach (var directory in CardDirectories())
            {
                var vendor = ReadText(Path.Combine(directory, "device", "vendor"));
                if (vendor == "0x1002" && ReadAmd(Path.Combine(directory, "device")) is { } amd)
                {
                    cards.Add(amd);
                }
                else if (vendor == "0x8086")
                {
                    intelSeen = true;
                }
            }

            if (intelSeen
                && await _run("intel_gpu_top", ["-J", "-s", "500", "-n", "2"], cancellationToken).ConfigureAwait(false) is { } intel
                && ParseIntelGpuTop(intel) is { } card)
            {
                cards.Add(card);
            }

            _cachedAt = _time.GetTimestamp();
            return _cached = cards;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _gate.Dispose();

    /// <summary>Parses <c>nvidia-smi --query-gpu=name,utilization.gpu,memory.used,memory.total,utilization.encoder,utilization.decoder --format=csv,noheader,nounits</c>.</summary>
    /// <param name="output">The program's output, one line per card.</param>
    /// <returns>One entry per understood line; fields shown as <c>[N/A]</c> are left out.</returns>
    public static IReadOnlyList<ResourceGpuDto> ParseNvidiaSmi(string output)
    {
        var cards = new List<ResourceGpuDto>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split(',', StringSplitOptions.TrimEntries);
            if (fields.Length < 6 || fields[0].Length == 0)
            {
                continue;
            }

            cards.Add(new ResourceGpuDto(
                "nvidia",
                fields[0],
                Number(fields[1]),
                Number(fields[2]) is { } used ? (long)(used * 1024 * 1024) : null,
                Number(fields[3]) is { } total ? (long)(total * 1024 * 1024) : null,
                Number(fields[4]),
                Number(fields[5])));
        }

        return cards;
    }

    /// <summary>Parses the output of <c>intel_gpu_top -J</c>: the last busy value of the render and the video engines.</summary>
    /// <param name="output">The program's output.</param>
    /// <returns>The card, or <see langword="null"/> when no engine is in the output.</returns>
    public static ResourceGpuDto? ParseIntelGpuTop(string output)
    {
        double? render = null;
        double? video = null;
        foreach (Match match in IntelEngine().Matches(output))
        {
            var busy = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (match.Groups[1].Value == "Render/3D")
            {
                render = busy;
            }
            else if (match.Groups[1].Value == "Video")
            {
                video = busy;
            }
        }

        return render is null && video is null ? null : new ResourceGpuDto("intel", null, render, null, null, video, video);
    }

    private string[] CardDirectories()
    {
        try
        {
            return Directory.Exists(_sysfsRoot)
                ? Directory.EnumerateDirectories(_sysfsRoot, "card*").Where(each => CardName().IsMatch(Path.GetFileName(each))).Order(StringComparer.Ordinal).ToArray()
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static ResourceGpuDto? ReadAmd(string device)
    {
        var busy = Number(ReadText(Path.Combine(device, "gpu_busy_percent")));
        if (busy is null)
        {
            return null;
        }

        return new ResourceGpuDto(
            "amd",
            ReadText(Path.Combine(device, "product_name")),
            busy,
            Number(ReadText(Path.Combine(device, "mem_info_vram_used"))) is { } used ? (long)used : null,
            Number(ReadText(Path.Combine(device, "mem_info_vram_total"))) is { } total ? (long)total : null);
    }

    private static double? Number(string? text) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= 0 ? value : null;

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<string?> RunToolAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        if (ResolveTool(program) is not { } path)
        {
            return null;
        }

        var start = new ProcessStartInfo(path) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ToolTimeout);
        using var process = TryStart(start);
        if (process is null)
        {
            return null;
        }

        try
        {
            process.StandardInput.Close();
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            var output = await process.StandardOutput.ReadToEndAsync(limit.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            _ = await error.ConfigureAwait(false);
            return process.ExitCode == 0 ? output : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    /// <summary>
    /// Finds a tool by name in fixed system folders and the absolute entries of <c>PATH</c>, never in the working
    /// directory or the server's own folder, where .NET would otherwise look first for a bare name (SECREVIEW L5).
    /// </summary>
    /// <param name="name">The program name, without a folder.</param>
    /// <returns>The full path of the program, or <see langword="null"/> when it is not installed.</returns>
    internal static string? ResolveTool(string name)
    {
        if (name.Contains('/', StringComparison.Ordinal) || name.Contains('\\', StringComparison.Ordinal))
        {
            return null;
        }

        var folders = new List<string> { "/usr/bin", "/usr/local/bin", "/bin", "/usr/sbin", "/usr/local/sbin", "/sbin" };
        folders.AddRange((Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Where(Path.IsPathRooted));
        return folders.Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists);
    }

    private static Process? TryStart(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // The program is not installed (or may not run): the server simply has no such card to read.
            return null;
        }
    }

    [GeneratedRegex(@"""(Render/3D|Video)(?:/\d+)?""\s*:\s*\{\s*""busy""\s*:\s*([0-9]+(?:\.[0-9]+)?)", RegexOptions.CultureInvariant)]
    private static partial Regex IntelEngine();

    [GeneratedRegex("^card[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex CardName();
}
