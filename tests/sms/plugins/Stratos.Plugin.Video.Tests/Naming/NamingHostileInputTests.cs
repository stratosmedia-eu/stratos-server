// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using Bogus;
using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>
/// Property tests for the naming parser on hostile paths (SEC-03.0): every entry point returns, without throwing,
/// well inside the 2 s timeout of a single expression. A timed-out expression counts as "no match" and is silent, so
/// the only sign of one is the time a call takes; the budget is below 2 s so that a single timeout fails the test.
/// </summary>
[Collection("Timing-sensitive naming tests")]
public sealed class NamingHostileInputTests
{
    /// <summary>
    /// The longest one call may take. The slowest call measured on a 4-core cloud runner is about 0.4 s
    /// (<see cref="TvPathParser"/> on a 64 KB path of "-1" names, where the optimistic "name.102" expression is
    /// quadratic in the length of one name); 1.2 s leaves three times that for a loaded CI runner and still fails on
    /// any 2 s timeout.
    /// </summary>
    private static readonly TimeSpan _callBudget = TimeSpan.FromSeconds(1.2);

    private static readonly (string Name, Action<string> Call)[] _entryPoints =
    [
        ("MovieNameParser.Parse(file)", path => MovieNameParser.Parse(path)),
        ("MovieNameParser.Parse(folder)", path => MovieNameParser.Parse(path, isDirectory: true)),
        ("TvPathParser.Parse", path => TvPathParser.Parse(path)),
        ("NameTags.Extract", path => NameTags.Extract(path)),
        ("SeasonFolderParser.GetEmbeddedSeasonNumber", path => SeasonFolderParser.GetEmbeddedSeasonNumber(path)),
        ("BareEpisodeNumber.Find", path => BareEpisodeNumber.Find(path)),
        ("ExtraDetector.Detect(file)", path => ExtraDetector.Detect(path, isDirectory: false)),
        ("ExtraDetector.Detect(folder)", path => ExtraDetector.Detect(path, isDirectory: true, extrasFolderIsSpecials: true)),
    ];

    static NamingHostileInputTests()
    {
        // Each compiled expression is turned into machine code on its first run, which is not part of any call's
        // budget. A path that an early expression matches would leave the later ones cold (seen in CI: 1.2 s for a
        // 761-character path), so the warm-up also uses paths that match nothing and run every expression.
        string[] warmUp =
        [
            "Show (2019) {tmdb-1}/Season 1/Show - S01E02 [720p].mkv",
            "qqq/zzz/vvv.mkv",
            "\u0001 qqq\r\n/[zzz] vvv (www)/xxx - yyy.mkv",
            "Movie Title (2020)/Movie Title (2020) - part1.mkv",
        ];
        foreach (var (_, call) in _entryPoints)
        {
            foreach (var path in warmUp)
            {
                call(path);
            }
        }
    }

    /// <summary>Gets the seeds of the random cases. Fixed, so CI is repeatable; a failure prints its seed.</summary>
    public static TheoryData<int> Seeds { get; } = [.. Enumerable.Range(1, 8)];

    /// <summary>Gets the units of <see cref="HostileNames.ShapeUnits"/>.</summary>
    public static TheoryData<string> ShapeUnits { get; } = [.. HostileNames.ShapeUnits];

    /// <summary>Random paths of everyday length: naming words, scripts, and control characters mixed.</summary>
    /// <param name="seed">The seed of the random source.</param>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void EntryPoints_RandomPaths_ReturnWithinBudget(int seed)
    {
        var random = new Randomizer(seed);
        for (var i = 0; i < 40; i++)
        {
            AssertAllEntryPointsReturn(HostileNames.RandomPath(random), $"seed {seed}, RandomPath #{i}");
        }
    }

    /// <summary>Random control-character and mixed-script paths.</summary>
    /// <param name="seed">The seed of the random source.</param>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void EntryPoints_ControlCharactersAndMixedScripts_ReturnWithinBudget(int seed)
    {
        var random = new Randomizer(seed);
        for (var i = 0; i < 10; i++)
        {
            AssertAllEntryPointsReturn(HostileNames.ControlCharacterPath(random), $"seed {seed}, ControlCharacterPath #{i}");
            AssertAllEntryPointsReturn(HostileNames.MixedScriptPath(random), $"seed {seed}, MixedScriptPath #{i}");
        }
    }

    /// <summary>Random 64 KB paths: one with names up to 255 characters, one nested thousands of folders deep.</summary>
    /// <param name="seed">The seed of the random source.</param>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void EntryPoints_LongAndDeepPaths_ReturnWithinBudget(int seed)
    {
        var random = new Randomizer(seed);
        AssertAllEntryPointsReturn(HostileNames.LongPath(random), $"seed {seed}, LongPath");
        AssertAllEntryPointsReturn(HostileNames.DeepPath(random), $"seed {seed}, DeepPath");
    }

    /// <summary>
    /// A 64 KB video path made of one backtracking shape (cut off by the length limit), the same shape just under
    /// the limit, so every episode expression runs on it, and as a single name of the longest length a file system allows.
    /// </summary>
    /// <param name="unit">The repeated text, from <see cref="HostileNames.ShapeUnits"/>.</param>
    [Theory]
    [MemberData(nameof(ShapeUnits))]
    public void EntryPoints_BacktrackingShapes_ReturnWithinBudget(string unit)
    {
        // The shape helper adds the leading slash the episode parser sees; the entry points take relative paths.
        var longPath = HostileNames.Shape(unit, HostileNames.LongLength, ".mkv")[1..];
        var longName = HostileNames.Shape(unit, HostileNames.MaxSegmentLength - 4, ".mkv")[1..];

        AssertAllEntryPointsReturn(longPath, $"shape \"{unit}\", 64 KB path");
        AssertAllEntryPointsReturn(longPath[^(NamingRegex.MaxInputLength - 20)..], $"shape \"{unit}\", path just under the length limit");
        AssertAllEntryPointsReturn("Show/Season 1/" + longName, $"shape \"{unit}\", 255-character name");
    }

    private static void AssertAllEntryPointsReturn(string path, string origin)
    {
        foreach (var (name, call) in _entryPoints)
        {
            // The fastest of three runs: load on the machine only adds time, and a real 2 s timeout shows in all three.
            var fastest = TimeSpan.MaxValue;
            Exception? exception = null;
            for (var run = 0; run < 3 && exception is null; run++)
            {
                var stopwatch = Stopwatch.StartNew();
                exception = Record.Exception(() => call(path));
                stopwatch.Stop();
                fastest = stopwatch.Elapsed < fastest ? stopwatch.Elapsed : fastest;
                if (fastest < _callBudget)
                {
                    break;
                }
            }

            var context = $"{name} on {origin}, {HostileNames.Describe(path)}";
            exception.Should().BeNull("{0} must not throw", context);
            fastest.Should().BeLessThan(_callBudget, "{0} must return well inside the 2 s expression timeout", context);
        }
    }
}
