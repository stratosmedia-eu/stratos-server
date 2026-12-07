// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Stratos.Core.Items.Queries;
using Stratos.MediaServer.Configuration;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Intro;

/// <summary>Reads the cached season detections written by the fingerprint jobs.</summary>
/// <param name="server">The server's cache configuration.</param>
internal sealed class IntroDetectionCache(IOptions<StratosOptions> server) : IItemSegmentSource
{
    /// <summary>Gets the directory for season detection results.</summary>
    /// <param name="cacheDir">The configured server cache directory.</param>
    /// <returns>The detection directory.</returns>
    internal static string DirectoryOf(string cacheDir) => Path.Combine(cacheDir, "intro", "detections");

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ItemSegmentDto>> ReadAsync(Guid seasonId, Guid itemId, CancellationToken cancellationToken)
    {
        var path = Path.Combine(DirectoryOf(server.Value.CacheDir), $"{seasonId:N}.json");
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, useAsync: true);
            var detections = await JsonSerializer.DeserializeAsync(stream, IntroDetectionJsonContext.Default.ListIntroDetectionResult, cancellationToken);
            var detection = detections?.Find(candidate => candidate.EpisodeId == itemId);
            if (detection is { Visible: true, StartMs: { } start, EndMs: { } end }
                && start >= 0 && end > start && end <= long.MaxValue / TimeSpan.TicksPerMillisecond)
            {
                return [new ItemSegmentDto(ItemSegmentKind.Intro, start, end)];
            }

            return [];
        }
        catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(List<IntroDetectionResult>))]
internal sealed partial class IntroDetectionJsonContext : JsonSerializerContext;
