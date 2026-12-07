// SPDX-License-Identifier: GPL-3.0-only
// SPDX-FileCopyrightText: 2022 ConfusedPolarBear
// SPDX-FileCopyrightText: 2024-2026 rlauuzo
// SPDX-FileCopyrightText: 2024-2026 AbandonedCart
// SPDX-FileCopyrightText: 2024-2026 Kilian von Pflugk
// Copyright (c) Stratos Contributors. Modified: adapted local episode consensus, gap bridging and start snapping for cache-backed season detection, 2026-10-29.
// Derived from: intro-skipper/IntroSkipper/Analyzers/ChromaprintAnalyzer.cs @ 36146503c210

using System.Numerics;
using System.Text.Json;

namespace Stratos.MediaServer.Intro;

/// <summary>A detected intro for one episode, including candidates hidden from playback by confidence.</summary>
/// <param name="EpisodeId">The episode.</param>
/// <param name="StartMs">The detected start, or null when no shared intro was found.</param>
/// <param name="EndMs">The detected end, or null when no shared intro was found.</param>
/// <param name="Confidence">The fraction of points in the proposed region that matched.</param>
/// <param name="Visible">Whether the candidate meets the display confidence threshold.</param>
internal sealed record IntroDetectionResult(Guid EpisodeId, long? StartMs, long? EndMs, double Confidence, bool Visible);

/// <summary>Matches season episode fingerprints and atomically stores the current detection results.</summary>
internal static class IntroDetection
{
    private const int MaximumBitDifferences = 6;
    private const int MinimumIntroSeconds = 15;
    private const int MaximumIntroSeconds = 120;
    private const double MinimumConfidence = 0.6;
    private const double PointDurationMs = 4096.0 / 11025 / 3 * 1000;
    private const double MaximumTimeSkipMs = 500;
    private const int ConsensusNeighborRadius = 2;
    private const int MinimumConsensusPeers = 2;
    private const double ConsensusMinimumRangeOverlap = 0.8;
    private const double BridgeMinimumRunMs = 8_000;
    private const double BridgeMaximumGapShare = 0.5;
    private const double StartSnapMs = 5_000;

    /// <summary>Compares each episode with its season peers and writes a complete result set after the scan succeeds.</summary>
    /// <param name="seasonId">The season.</param>
    /// <param name="episodes">The episodes with current fingerprints.</param>
    /// <param name="directory">The detection cache directory.</param>
    /// <param name="cancellationToken">Token to cancel the scan before results are committed.</param>
    internal static async Task<IReadOnlyList<IntroDetectionResult>> DetectAndStoreAsync(
        Guid seasonId,
        IReadOnlyList<(Guid Id, IntroFingerprints Fingerprints)> episodes,
        string directory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(episodes);
        cancellationToken.ThrowIfCancellationRequested();
        if (episodes.Count < 2)
        {
            var previous = Path.Combine(directory, $"{seasonId:N}.json");
            if (File.Exists(previous)) File.Delete(previous);
            return [];
        }

        var results = new List<IntroDetectionResult>(episodes.Count);
        for (var episodeIndex = 0; episodeIndex < episodes.Count; episodeIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var episode = episodes[episodeIndex];
            var points = IntroPoints(episode.Fingerprints);
            var left = Math.Max(0, episodeIndex - ConsensusNeighborRadius);
            var right = Math.Min(episodes.Count - 1, episodeIndex + ConsensusNeighborRadius);
            var neighborCount = right - left;
            var matches = new List<(int PeerIndex, double Start, double End, double Confidence)>(neighborCount);
            for (var peerIndex = left; peerIndex <= right; peerIndex++)
            {
                if (peerIndex == episodeIndex) continue;
                cancellationToken.ThrowIfCancellationRequested();
                var peer = episodes[peerIndex];
                var match = FindSharedRegion(points, IntroPoints(peer.Fingerprints));
                if (match.End > match.Start)
                {
                    matches.Add((peerIndex, match.Start, match.End, match.Confidence));
                }
            }

            var best = SelectLocalConsensus(matches, Math.Min(MinimumConsensusPeers, neighborCount));
            var detected = best.End > best.Start;
            var startMs = best.Start * PointDurationMs;
            if (detected && startMs <= StartSnapMs)
            {
                startMs = 0;
            }

            results.Add(new IntroDetectionResult(
                episode.Id,
                detected ? (long)Math.Round(startMs) : null,
                detected ? (long)Math.Round(best.End * PointDurationMs) : null,
                best.Confidence,
                detected && best.Confidence >= MinimumConfidence));
        }

        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{seasonId:N}.json");
        var partial = path + ".part";
        try
        {
            await using (var stream = File.Create(partial))
            {
                await JsonSerializer.SerializeAsync(stream, results, IntroDetectionJsonContext.Default.ListIntroDetectionResult, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(partial, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
        return results;
    }

    /// <summary>Finds the longest shared run in two fingerprints, allowing small bit differences and offset starts.</summary>
    internal static (double Start, double End, double Confidence) FindSharedRegion(IReadOnlyList<uint> left, IReadOnlyList<uint> right)
    {
        var minimumPoints = (int)Math.Ceiling(MinimumIntroSeconds * 1000 / PointDurationMs);
        var maximumPoints = (int)Math.Floor(MaximumIntroSeconds * 1000 / PointDurationMs);
        var bestStart = -1;
        var bestEnd = -1;
        var bestMatches = 0;
        var bestSpan = 0;
        var rightIndex = new Dictionary<uint, int>(right.Count);
        for (var index = 0; index < right.Count; index++) rightIndex[right[index]] = index;
        var shiftVotes = new Dictionary<int, int>();
        for (var index = 0; index < left.Count; index++)
        {
            if (!rightIndex.TryGetValue(left[index], out var rightPosition)) continue;
            for (var adjustment = -2; adjustment <= 2; adjustment++)
            {
                var shift = index - rightPosition + adjustment;
                shiftVotes[shift] = shiftVotes.GetValueOrDefault(shift) + 1;
            }
        }

        var shifts = shiftVotes.OrderByDescending(pair => pair.Value).Take(8).Select(pair => pair.Key).ToArray();

        foreach (var shift in shifts)
        {
            var leftStart = Math.Max(0, shift);
            var rightStart = Math.Max(0, -shift);
            var length = Math.Min(left.Count - leftStart, right.Count - rightStart);
            if (length < minimumPoints) continue;

            var runs = new List<(int Start, int End, int Matches)>();
            var runStart = -1;
            var lastMatch = -1;
            var matchCount = 0;
            for (var index = 0; index < length; index++)
            {
                var isMatch = BitOperations.PopCount(left[leftStart + index] ^ right[rightStart + index]) <= MaximumBitDifferences;
                if (isMatch)
                {
                    if (lastMatch >= 0 && (index - lastMatch) * PointDurationMs > MaximumTimeSkipMs)
                    {
                        runs.Add((leftStart + runStart, leftStart + lastMatch + 1, matchCount));
                        runStart = -1;
                        matchCount = 0;
                    }

                    runStart = runStart < 0 ? index : runStart;
                    lastMatch = index;
                    matchCount++;
                    if (lastMatch + 1 - runStart >= maximumPoints)
                    {
                        SelectRun(leftStart + runStart, leftStart + runStart + maximumPoints, maximumPoints, ref bestStart, ref bestEnd, ref bestMatches, ref bestSpan);
                        runStart++;
                        matchCount--;
                    }
                }
            }

            if (runStart >= 0)
            {
                runs.Add((leftStart + runStart, leftStart + lastMatch + 1, matchCount));
            }

            foreach (var run in BridgeRuns(runs, maximumPoints))
            {
                SelectRun(run.Start, run.End, run.Matches, ref bestStart, ref bestEnd, ref bestMatches, ref bestSpan);
            }
        }

        if (bestStart < 0 || bestSpan < minimumPoints) return (0, 0, 0);
        return (bestStart, bestEnd, bestSpan == 0 ? 0 : (double)bestMatches / bestSpan);
    }

    private static (double Start, double End, double Confidence) SelectLocalConsensus(
        IReadOnlyList<(int PeerIndex, double Start, double End, double Confidence)> matches,
        int requiredPeers)
    {
        var bestSupport = 0;
        var best = (Start: 0d, End: 0d, Confidence: 0d);
        foreach (var seed in matches)
        {
            var group = matches.Where(match => CompatibleRanges(seed, match)).ToArray();
            var support = group.Select(match => match.PeerIndex).Distinct().Count();
            if (support < requiredPeers)
            {
                continue;
            }

            var candidate = group
                .OrderByDescending(match => match.Confidence)
                .ThenByDescending(match => match.End - match.Start)
                .First();
            if (support > bestSupport
                || (support == bestSupport && candidate.Confidence > best.Confidence)
                || (support == bestSupport && candidate.Confidence == best.Confidence && candidate.End - candidate.Start > best.End - best.Start))
            {
                bestSupport = support;
                best = (candidate.Start, candidate.End, candidate.Confidence);
            }
        }

        return best;
    }

    private static bool CompatibleRanges(
        (int PeerIndex, double Start, double End, double Confidence) left,
        (int PeerIndex, double Start, double End, double Confidence) right)
    {
        var overlap = Math.Max(0, Math.Min(left.End, right.End) - Math.Max(left.Start, right.Start));
        var longer = Math.Max(left.End - left.Start, right.End - right.Start);
        return longer > 0 && overlap / longer >= ConsensusMinimumRangeOverlap;
    }

    private static List<(int Start, int End, int Matches)> BridgeRuns(
        List<(int Start, int End, int Matches)> runs,
        int maximumPoints)
    {
        if (runs.Count < 2)
        {
            return runs;
        }

        var bridged = new List<(int Start, int End, int Matches)>(runs.Count);
        var current = runs[0];
        for (var index = 1; index < runs.Count; index++)
        {
            var next = runs[index];
            var currentDuration = (current.End - current.Start) * PointDurationMs;
            var nextDuration = (next.End - next.Start) * PointDurationMs;
            var gap = (next.Start - current.End) * PointDurationMs;
            var joinedDuration = (next.End - current.Start) * PointDurationMs;
            var bridge = currentDuration >= BridgeMinimumRunMs
                && nextDuration >= BridgeMinimumRunMs
                && gap >= 0
                && gap <= Math.Min(currentDuration, nextDuration) * BridgeMaximumGapShare
                && joinedDuration <= maximumPoints * PointDurationMs;
            if (bridge)
            {
                current = (current.Start, next.End, current.Matches + next.Matches);
            }
            else
            {
                bridged.Add(current);
                current = next;
            }
        }

        bridged.Add(current);
        return bridged;
    }

    private static void SelectRun(int start, int end, int matches, ref int bestStart, ref int bestEnd, ref int bestMatches, ref int bestSpan)
    {
        if (end - start > bestEnd - bestStart)
        {
            bestStart = start;
            bestEnd = end;
            bestMatches = matches;
            bestSpan = end - start;
        }
    }

    private static IReadOnlyList<uint> IntroPoints(IntroFingerprints fingerprints) =>
        fingerprints.Regions.FirstOrDefault(region => region.Name == FingerprintRegion.Intro)?.Unpack() ?? [];
}
