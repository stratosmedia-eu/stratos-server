// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text.Json;

namespace Stratos.MediaServer.Intro;

/// <summary>One fingerprinted stretch of an episode.</summary>
/// <param name="Name"><c>intro</c> (from the start) or <c>credits</c> (from the end).</param>
/// <param name="StartMs">Where in the episode the stretch starts.</param>
/// <param name="DurationMs">How long the stretch is.</param>
/// <param name="Points">The Chromaprint sub-fingerprints (<c>fpcalc -raw</c>, algorithm 2), as little-endian 32-bit values in Base64.</param>
public sealed record FingerprintRegion(string Name, long StartMs, long DurationMs, string Points)
{
    /// <summary>The name of the region at the start of the episode.</summary>
    public const string Intro = "intro";

    /// <summary>The name of the region at the end of the episode.</summary>
    public const string Credits = "credits";

    /// <summary>Packs sub-fingerprints into the stored form.</summary>
    /// <param name="points">The sub-fingerprints.</param>
    /// <returns>The Base64 text.</returns>
    public static string Pack(IReadOnlyList<uint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var bytes = new byte[points.Count * sizeof(uint)];
        for (var i = 0; i < points.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * sizeof(uint)), points[i]);
        }

        return Convert.ToBase64String(bytes);
    }

    /// <summary>Unpacks the stored sub-fingerprints.</summary>
    /// <returns>The sub-fingerprints.</returns>
    public IReadOnlyList<uint> Unpack()
    {
        var bytes = Convert.FromBase64String(Points);
        var points = new uint[bytes.Length / sizeof(uint)];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i * sizeof(uint)));
        }

        return points;
    }
}

/// <summary>The fingerprints of one episode, as INTRO-02 reads them to compare the episodes of a season.</summary>
/// <param name="Key">Identifies the file and the settings (path, modification time, minutes); a different value means the fingerprints are stale.</param>
/// <param name="Regions">The fingerprinted stretches (one or two).</param>
public sealed record IntroFingerprints(string Key, IReadOnlyList<FingerprintRegion> Regions)
{
    /// <summary>The name of the file in an item's folder.</summary>
    public const string FileName = "fingerprints.json";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    /// <summary>Gets the folder of an item's fingerprints.</summary>
    /// <param name="cacheDir">The server's cache folder.</param>
    /// <param name="itemId">The episode.</param>
    /// <returns>The folder (<c>{cache}/intro/{item}</c>), which may not exist.</returns>
    public static string DirectoryOf(string cacheDir, Guid itemId) => Path.Combine(cacheDir, "intro", itemId.ToString("N"));

    /// <summary>Reads an episode's fingerprints.</summary>
    /// <param name="directory">The item's folder.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The fingerprints, or <c>null</c> when there are none (or the file is unreadable, which counts as none).</returns>
    public static async Task<IntroFingerprints?> ReadAsync(string directory, CancellationToken cancellationToken)
    {
        var file = Path.Combine(directory, FileName);
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(file);
            return await JsonSerializer.DeserializeAsync<IntroFingerprints>(stream, _json, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes the fingerprints, replacing any earlier file in one step.</summary>
    /// <param name="directory">The item's folder; created when it is missing.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    public async Task WriteAsync(string directory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, FileName);
        var partial = file + ".part";
        await File.WriteAllTextAsync(partial, JsonSerializer.Serialize(this, _json), cancellationToken).ConfigureAwait(false);
        File.Move(partial, file, overwrite: true);
    }
}
