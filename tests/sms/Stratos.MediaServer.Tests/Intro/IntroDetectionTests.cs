// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using System.Text.Json;
using Stratos.MediaServer.Intro;

namespace Stratos.MediaServer.Tests.Intro;

/// <summary>Checks season intro detection against generated, labeled raw Chromaprint fixtures.</summary>
public sealed class IntroDetectionTests
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly ITestOutputHelper _output;

    /// <summary>Creates the fixture tests.</summary>
    /// <param name="output">Captures measured precision and recall.</param>
    public IntroDetectionTests(ITestOutputHelper output) => _output = output;

    /// <summary>Measures detection on episodes with offsets, a cold open, an altered intro, and no intro.</summary>
    [Fact]
    public async Task DetectAndStore_SyntheticSeason_MeetsPrecisionAndRecallTargets()
    {
        var fixture = ReadFixture();
        var episodes = fixture.Episodes.Select(episode => (
            Guid.Parse($"00000000-0000-0000-0000-{episode.Episode + 1:000000000000}"),
            new IntroFingerprints($"fixture-{episode.Episode}", [new FingerprintRegion(
                FingerprintRegion.Intro, 0, episode.Points.Count * 123L, FingerprintRegion.Pack(episode.Points))]),
            episode)).ToArray();
        var directory = Path.Combine(Path.GetTempPath(), $"stratos-intro-detection-{Guid.NewGuid():N}");

        try
        {
            var results = await IntroDetection.DetectAndStoreAsync(
                Guid.NewGuid(), episodes.Select(e => (e.Item1, e.Item2)).ToArray(), directory, CancellationToken.None);
            var labeled = episodes.Where(e => e.episode.LabelStartMs is not null).ToArray();
            var truePositives = labeled.Count(e => results.Single(result => result.EpisodeId == e.Item1).Visible);
            var falsePositives = episodes.Count(e => e.episode.LabelStartMs is null && results.Single(result => result.EpisodeId == e.Item1).Visible);
            var precision = (double)truePositives / (truePositives + falsePositives);
            var recall = (double)truePositives / labeled.Length;
            _output.WriteLine($"synthetic season precision={precision:F3}; recall={recall:F3}; true positives={truePositives}; false positives={falsePositives}; labeled={labeled.Length}");

            precision.Should().BeGreaterThanOrEqualTo(0.9);
            recall.Should().BeGreaterThanOrEqualTo(0.8);
            results.Should().HaveCount(6);
            results.Single(result => result.EpisodeId == episodes[5].Item1).Visible.Should().BeFalse();
            foreach (var episode in labeled)
            {
                var detected = results.Single(result => result.EpisodeId == episode.Item1);
                detected.StartMs.Should().NotBeNull();
                detected.EndMs.Should().NotBeNull();
                Math.Abs(detected.StartMs.GetValueOrDefault() - episode.episode.LabelStartMs.GetValueOrDefault()).Should().BeLessThanOrEqualTo(3_000);
                Math.Abs(detected.EndMs.GetValueOrDefault() - episode.episode.LabelEndMs.GetValueOrDefault()).Should().BeLessThanOrEqualTo(3_000);
            }

            var stored = await File.ReadAllTextAsync(Directory.GetFiles(directory, "*.json").Single(), TestContext.Current.CancellationToken);
            JsonDocument.Parse(stored).RootElement.GetArrayLength().Should().Be(6);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Does not create a result for a season with one episode.</summary>
    [Fact]
    public async Task DetectAndStore_SingleEpisode_ReturnsNoComparison()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"stratos-intro-detection-{Guid.NewGuid():N}");
        var episode = new IntroFingerprints("one", [new FingerprintRegion(FingerprintRegion.Intro, 0, 60_000, FingerprintRegion.Pack(Enumerable.Repeat(42u, 500).ToArray()))]);
        (await IntroDetection.DetectAndStoreAsync(Guid.NewGuid(), [(Guid.NewGuid(), episode)], directory, CancellationToken.None)).Should().BeEmpty();
        Directory.Exists(directory).Should().BeFalse();
    }

    /// <summary>Keeps a low-confidence candidate in cache while marking it hidden.</summary>
    [Fact]
    public async Task DetectAndStore_LowConfidenceCandidate_IsStoredButHidden()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"stratos-intro-detection-{Guid.NewGuid():N}");
        var left = Enumerable.Range(0, 600).Select(index => (uint)(index + 1) * 101).ToArray();
        var right = left.Select((point, index) => index % 4 == 0 ? point : point ^ uint.MaxValue).ToArray();
        var episodes = new[]
        {
            (Guid.NewGuid(), new IntroFingerprints("left", [new FingerprintRegion(FingerprintRegion.Intro, 0, 74_000, FingerprintRegion.Pack(left))])),
            (Guid.NewGuid(), new IntroFingerprints("right", [new FingerprintRegion(FingerprintRegion.Intro, 0, 74_000, FingerprintRegion.Pack(right))])),
        };

        try
        {
            var results = await IntroDetection.DetectAndStoreAsync(Guid.NewGuid(), episodes, directory, CancellationToken.None);
            results.Should().HaveCount(2);
            results.Should().OnlyContain(result => result.StartMs.HasValue && result.EndMs.HasValue && result.Confidence < 0.6 && !result.Visible);
            JsonDocument.Parse(await File.ReadAllTextAsync(Directory.GetFiles(directory, "*.json").Single(), TestContext.Current.CancellationToken))
                .RootElement.GetArrayLength().Should().Be(2);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Uses nearby episode consensus when a season changes its opening theme.</summary>
    [Fact]
    public async Task DetectAndStore_OpeningChangesMidSeason_UsesLocalConsensus()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"stratos-intro-detection-{Guid.NewGuid():N}");
        var firstTheme = CreateRandomPoints(400, 17);
        var secondTheme = CreateRandomPoints(400, 29);
        var episodes = Enumerable.Range(0, 6)
            .Select(index => (Guid.NewGuid(), new IntroFingerprints(
                $"episode-{index}",
                [new FingerprintRegion(
                    FingerprintRegion.Intro,
                    0,
                    49_200,
                    FingerprintRegion.Pack(index < 3 ? firstTheme : secondTheme))])))
            .ToArray();

        try
        {
            var results = await IntroDetection.DetectAndStoreAsync(Guid.NewGuid(), episodes, directory, CancellationToken.None);
            results.Should().HaveCount(6);
            results.Should().OnlyContain(result => result.Visible);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Joins two substantial matching runs when a short overlay separates them.</summary>
    [Fact]
    public void FindSharedRegion_BridgesShortGapBetweenLongRuns()
    {
        var left = CreateRandomPoints(165, 43);
        var right = CreateRandomPoints(165, 71);
        Array.Copy(left, 0, right, 0, 70);
        Array.Copy(left, 95, right, 95, 70);

        var match = IntroDetection.FindSharedRegion(left, right);

        match.Start.Should().Be(0);
        match.End.Should().Be(165);
        match.Confidence.Should().BeGreaterThan(0.8);
    }

    /// <summary>
    /// Finds a shared run that ends at the tail of a shifted overlap when one side is longer
    /// (intro-skipper 3614650: a bound of min(length) - |shift| dropped those last aligned points), in both argument orders.
    /// </summary>
    [Fact]
    public void FindSharedRegion_ShiftedPairWithRunAtOverlapEnd_ComparesWholeOverlap()
    {
        // The longer side is offset by 50 points; the 150-point run fills the end of the whole overlap
        // (right 150..299, left 200..349). A bound of 300 - 50 = 250 would see only 100 of them,
        // under the 15 s minimum, and report no intro.
        var longer = CreateRandomPoints(400, 11);
        var shorter = CreateRandomPoints(300, 29);
        Array.Copy(longer, 200, shorter, 150, 150);

        var forward = IntroDetection.FindSharedRegion(longer, shorter);
        var swapped = IntroDetection.FindSharedRegion(shorter, longer);

        forward.Start.Should().Be(200);
        forward.End.Should().Be(350);
        forward.Confidence.Should().BeGreaterThan(0.9);
        swapped.Start.Should().Be(150);
        swapped.End.Should().Be(300);
        swapped.Confidence.Should().BeGreaterThan(0.9);
    }

    /// <summary>Snaps a detected start within five seconds of the episode start to zero.</summary>
    [Fact]
    public async Task DetectAndStore_StartWithinFiveSeconds_SnapsToZero()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"stratos-intro-detection-{Guid.NewGuid():N}");
        var shared = CreateRandomPoints(140, 83);
        var left = CreateRandomPoints(8, 97).Concat(shared).ToArray();
        var right = shared.ToArray();
        var episodes = new[]
        {
            (Guid.NewGuid(), new IntroFingerprints("left", [new FingerprintRegion(FingerprintRegion.Intro, 0, 142_000, FingerprintRegion.Pack(left))])),
            (Guid.NewGuid(), new IntroFingerprints("right", [new FingerprintRegion(FingerprintRegion.Intro, 0, 123_000, FingerprintRegion.Pack(right))])),
        };

        try
        {
            var results = await IntroDetection.DetectAndStoreAsync(Guid.NewGuid(), episodes, directory, CancellationToken.None);
            results.Should().OnlyContain(result => result.Visible && result.StartMs == 0);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Does not write a partial season result after cancellation.</summary>
    [Fact]
    public async Task DetectAndStore_CancelledBeforeComparison_DoesNotWriteResults()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"stratos-intro-detection-{Guid.NewGuid():N}");
        var fingerprints = new IntroFingerprints("cancel", [new FingerprintRegion(FingerprintRegion.Intro, 0, 60_000, FingerprintRegion.Pack(Enumerable.Repeat(42u, 500).ToArray()))]);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await FluentActions.Invoking(() => IntroDetection.DetectAndStoreAsync(
            Guid.NewGuid(), [(Guid.NewGuid(), fingerprints), (Guid.NewGuid(), fingerprints)], directory, cancellation.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        Directory.Exists(directory).Should().BeFalse();
    }

    private static Fixture ReadFixture()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(name => name.EndsWith("synthetic-season.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"Fixture resource {resource} is unavailable.");
        return JsonSerializer.Deserialize<Fixture>(stream, _json)!;
    }

    private static uint[] CreateRandomPoints(int count, int seed)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, count).Select(_ => (uint)random.NextInt64(1, uint.MaxValue)).ToArray();
    }

    private sealed record Fixture(string Generator, IReadOnlyList<FixtureEpisode> Episodes);
    private sealed record FixtureEpisode(int Episode, long? LabelStartMs, long? LabelEndMs, IReadOnlyList<uint> Points);
}
