// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Status;

/// <summary>
/// Reads processor and memory use of the server process and its machine (SSM-10.2), the cheap way: <c>/proc</c> and the
/// cgroup files on Linux, the process counters elsewhere. A number the system does not give is left out.
/// </summary>
/// <param name="time">The clock.</param>
public sealed class HostResources(TimeProvider time)
{
    private static readonly TimeSpan MinSampleGap = TimeSpan.FromSeconds(2);

    private readonly Lock _lock = new();
    private long _lastTicks;
    private (long Busy, long Total)? _lastHost;
    private TimeSpan _lastProcess;
    private ResourceCpuDto _cpu = new(Environment.ProcessorCount);

    /// <summary>Gets processor use since the previous sample; samples at most every two seconds, so callers share one reading.</summary>
    /// <returns>The processor use.</returns>
    public ResourceCpuDto ReadCpu()
    {
        lock (_lock)
        {
            var now = time.GetTimestamp();
            if (_lastTicks != 0 && time.GetElapsedTime(_lastTicks, now) < MinSampleGap)
            {
                return _cpu;
            }

            using var self = Process.GetCurrentProcess();
            var process = self.TotalProcessorTime;
            var host = ReadHostCpuTimes();
            double? processPercent = null;
            double? hostPercent = null;
            if (_lastTicks != 0)
            {
                var wall = time.GetElapsedTime(_lastTicks, now).TotalSeconds;
                if (wall > 0)
                {
                    processPercent = Math.Round(Math.Clamp((process - _lastProcess).TotalSeconds / wall / Environment.ProcessorCount * 100, 0, 100), 1);
                }

                if (host is { } current && _lastHost is { } previous && current.Total > previous.Total)
                {
                    hostPercent = Math.Round(Math.Clamp((current.Busy - previous.Busy) * 100.0 / (current.Total - previous.Total), 0, 100), 1);
                }
            }

            _lastTicks = now;
            _lastProcess = process;
            _lastHost = host;
            return _cpu = new ResourceCpuDto(Environment.ProcessorCount, processPercent, hostPercent);
        }
    }

    /// <summary>Gets memory use.</summary>
    /// <returns>The process's working set and, where the system says, the machine's total and used memory.</returns>
    public ResourceMemoryDto ReadMemory()
    {
        var processBytes = Environment.WorkingSet;
        long? total = null;
        long? used = null;
        if (OperatingSystem.IsLinux())
        {
            if (TryRead("/proc/meminfo") is { } info && ParseMeminfo(info) is { } memory)
            {
                (total, used) = memory;
            }

            var limit = ParseCgroupLimit(TryRead("/sys/fs/cgroup/memory.max"));
            if (limit is { } max && (total is null || max < total) && ParseLong(TryRead("/sys/fs/cgroup/memory.current")) is { } current)
            {
                (total, used) = (max, current);
            }
        }
        else
        {
            var info = GC.GetGCMemoryInfo();
            total = info.TotalAvailableMemoryBytes > 0 ? info.TotalAvailableMemoryBytes : null;
        }

        return new ResourceMemoryDto(processBytes, total, used);
    }

    /// <summary>Parses the first line of <c>/proc/stat</c>.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>Busy and total jiffies of all processors, or <see langword="null"/> when the line is not understood.</returns>
    public static (long Busy, long Total)? ParseProcStat(string text)
    {
        var line = text.AsSpan();
        var end = line.IndexOf('\n');
        var parts = (end < 0 ? line : line[..end]).ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5 || parts[0] != "cpu")
        {
            return null;
        }

        var values = new List<long>();
        foreach (var part in parts.Skip(1).Take(8))
        {
            if (!long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                return null;
            }

            values.Add(value);
        }

        // user nice system idle iowait irq softirq steal: idle and iowait are not busy.
        var total = values.Sum();
        var idle = values[3] + (values.Count > 4 ? values[4] : 0);
        return (total - idle, total);
    }

    /// <summary>Parses <c>/proc/meminfo</c>.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>Total and used bytes (total minus available), or <see langword="null"/> when a line is missing.</returns>
    public static (long Total, long Used)? ParseMeminfo(string text)
    {
        long? total = null;
        long? available = null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
            {
                total = KiloBytes(line);
            }
            else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
            {
                available = KiloBytes(line);
            }
        }

        return total is { } t && available is { } a ? (t, Math.Max(0, t - a)) : null;
    }

    /// <summary>Parses a cgroup v2 <c>memory.max</c>.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The limit in bytes, or <see langword="null"/> for <c>max</c> (no limit) or nothing.</returns>
    public static long? ParseCgroupLimit(string? text) => ParseLong(text);

    private static long? KiloBytes(string line)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var kb) ? kb * 1024 : null;
    }

    private static long? ParseLong(string? text) =>
        long.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static (long Busy, long Total)? ReadHostCpuTimes() =>
        OperatingSystem.IsLinux() && TryRead("/proc/stat") is { } text ? ParseProcStat(text) : null;

    private static string? TryRead(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
