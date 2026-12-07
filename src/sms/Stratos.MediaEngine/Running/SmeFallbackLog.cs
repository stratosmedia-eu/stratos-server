// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;

namespace Stratos.MediaEngine.Running;

/// <summary>
/// The argument hashes of runs that sme handed to FFmpeg (D12), each logged once per process start. The set is bounded: when it
/// is full the oldest hash is forgotten, so a hash can be logged again only after that many other fallbacks.
/// </summary>
/// <param name="capacity">How many hashes are remembered.</param>
internal sealed class SmeFallbackLog(int capacity = SmeFallbackLog.DefaultCapacity)
{
    /// <summary>The hashes remembered by default.</summary>
    public const int DefaultCapacity = 256;

    private readonly object _gate = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = new();

    /// <summary>Records a hash.</summary>
    /// <param name="argsHash">The args hash from sme's report.</param>
    /// <returns><c>true</c> the first time the hash is seen (while it is remembered); <c>false</c> after that.</returns>
    public bool TryMark(string argsHash)
    {
        ArgumentException.ThrowIfNullOrEmpty(argsHash);
        lock (_gate)
        {
            if (!_seen.Add(argsHash))
            {
                return false;
            }

            _order.Enqueue(argsHash);
            while (_order.Count > capacity)
            {
                _seen.Remove(_order.Dequeue());
            }

            return true;
        }
    }

    /// <summary>The distinct args hashes of the report's lines whose mode is <c>fallback</c>, in report order.</summary>
    /// <param name="reportText">The report, one JSON object per line.</param>
    /// <returns>The hashes; empty when there are none.</returns>
    public static IReadOnlyList<string> FallbackHashes(string reportText)
    {
        ArgumentNullException.ThrowIfNull(reportText);
        var hashes = new List<string>();
        foreach (var line in reportText.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                using var json = JsonDocument.Parse(line);
                var root = json.RootElement;
                if (root.ValueKind == JsonValueKind.Object
                    && root.TryGetProperty("mode", out var mode) && mode.ValueKind == JsonValueKind.String && mode.GetString() == "fallback"
                    && root.TryGetProperty("args_hash", out var hash) && hash.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(hash.GetString())
                    && !hashes.Contains(hash.GetString()!))
                {
                    hashes.Add(hash.GetString()!);
                }
            }
            catch (JsonException)
            {
                // A half-written last line: ignored.
            }
        }

        return hashes;
    }
}
