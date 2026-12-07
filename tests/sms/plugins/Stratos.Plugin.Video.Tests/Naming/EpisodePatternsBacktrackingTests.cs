// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>
/// Every expression in <see cref="EpisodePatterns"/> on its own, against the shapes that make a backtracking
/// expression slow (SEC-03.0). The test judges how the time <b>grows</b> with the length (full against a quarter of it), not the time itself, so a
/// loaded machine does not fail it (GAPS #39): an expression whose time grows faster than with the square of the
/// length (cubic, exponential) fails with its name and the shape.
/// </summary>
[Collection("Timing-sensitive naming tests")]
public sealed class EpisodePatternsBacktrackingTests
{
    /// <summary>
    /// A ceiling that only a runaway expression reaches: twice the production timeout. Anything below it is judged by
    /// its growth. (The slowest expression, E10, takes about 0.3 s at the length limit on an idle machine and over 1 s
    /// on a loaded CI runner.)
    /// </summary>
    private static readonly TimeSpan _ceiling = TimeSpan.FromSeconds(4);

    /// <summary>
    /// The regular expression's own wall-clock timeout, a safety net so a runaway expression ends. It is far above
    /// <see cref="_ceiling"/> because the judgement is made on the thread's CPU time, which a busy machine does not inflate
    /// (GAPS #53); the wall clock only has to be long enough that load alone never reaches it.
    /// </summary>
    private static readonly TimeSpan _safetyTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Four times the length may at most multiply the time by this: 16 for quadratic, 64 for cubic. Quarter length
    /// separates the two far better than half length: measured, the quadratic expressions grow about 6× per doubling
    /// (slightly worse than the pure square), which left no room under a doubling limit.
    /// </summary>
    private const double MaxGrowthOnQuadrupling = 32;

    /// <summary>
    /// The growth is judged only for an expression this slow at the length limit. A faster one is harmless there,
    /// whatever its growth (the limit caps the input), and its timings at a quarter of the length are mostly noise.
    /// </summary>
    private static readonly TimeSpan _noiseFloor = TimeSpan.FromMilliseconds(200);

    /// <summary>Gets the expressions by name: <c>E</c> + index in <see cref="EpisodePatterns.Expressions"/>, <c>M</c> + index in <see cref="EpisodePatterns.MultipleEpisodeExpressions"/>.</summary>
    public static TheoryData<string> PatternNames { get; } =
    [
        .. EpisodePatterns.Expressions.Select((_, i) => "E" + i),
        .. EpisodePatterns.MultipleEpisodeExpressions.Select((_, i) => "M" + i),
    ];

    /// <summary>
    /// The expression finishes every shape, as a 255-character name and as the longest path the parser hands to an
    /// expression (<see cref="NamingRegex.MaxInputLength"/>), well inside a generous ceiling, and its time grows at most
    /// with the square of the length.
    /// </summary>
    /// <param name="patternName">The expression, as named in <see cref="PatternNames"/>.</param>
    [Theory]
    [MemberData(nameof(PatternNames))]
    public void Match_BacktrackingShapes_GrowsAtMostWithTheSquareOfTheLength(string patternName)
    {
        var production = Lookup(patternName).Regex;
        var regex = new Regex(production.ToString(), production.Options, _safetyTimeout);

        foreach (var unit in HostileNames.ShapeUnits)
        {
            foreach (var ending in new[] { ".mkv", "!" })
            {
                foreach (var (full, quarter) in Inputs(unit, ending))
                {
                    var fullTime = Time(regex, full, out var exception);
                    exception.Should().BeNull(
                        "{0} must finish well inside {1}; shape \"{2}\" + \"{3}\", {4}",
                        patternName,
                        _ceiling,
                        unit,
                        ending,
                        HostileNames.Describe(full));
                    fullTime.Should().BeLessThan(
                        _ceiling,
                        "{0} must finish well inside {1} of CPU time; shape \"{2}\" + \"{3}\", {4}",
                        patternName,
                        _ceiling,
                        unit,
                        ending,
                        HostileNames.Describe(full));

                    if (fullTime < _noiseFloor)
                    {
                        continue;
                    }

                    var (growth, quarterTime) = Growth(regex, full, quarter, fullTime);
                    growth.Should().BeLessThanOrEqualTo(
                        MaxGrowthOnQuadrupling,
                        "{0} must grow at most with the square of the length; shape \"{1}\" + \"{2}\": {3:F0} ms at {4} characters, {5:F1} ms at a quarter",
                        patternName,
                        unit,
                        ending,
                        fullTime.TotalMilliseconds,
                        full.Length,
                        quarterTime.TotalMilliseconds);
                }
            }
        }
    }

    // Each input at its full length and at a quarter of it. The last one is a single name as long as the limit: no file
    // system makes one, but a hostile share could claim it, and a loop that is cubic in one name only shows there
    // (second read SEC-02.R1).
    private static IEnumerable<(string Full, string Quarter)> Inputs(string unit, string ending)
    {
        yield return (
            HostileNames.Shape(unit, HostileNames.MaxSegmentLength - ending.Length, ending),
            HostileNames.Shape(unit, (HostileNames.MaxSegmentLength / 4) - ending.Length, ending));
        yield return (
            HostileNames.Shape(unit, NamingRegex.MaxInputLength - ending.Length - 1, ending),
            HostileNames.Shape(unit, (NamingRegex.MaxInputLength / 4) - ending.Length - 1, ending));
        yield return (OneLongName(unit, ending, NamingRegex.MaxInputLength), OneLongName(unit, ending, NamingRegex.MaxInputLength / 4));
    }

    private static string OneLongName(string unit, string ending, int length) =>
        "/" + string.Concat(Enumerable.Repeat(unit, (length / unit.Length) + 1))[..(length - ending.Length - 1)] + ending;

    // Load can slow the full-length run and spare the quarter, which looks like steep growth. A real one shows on every
    // measurement, so a growth over the limit is measured again, up to three times, and the lowest one counts.
    private static (double Growth, TimeSpan QuarterTime) Growth(Regex regex, string full, string quarter, TimeSpan fullTime)
    {
        var lowest = (Growth: double.MaxValue, QuarterTime: TimeSpan.Zero);
        for (var measurement = 0; measurement < 3; measurement++)
        {
            if (measurement > 0)
            {
                fullTime = Time(regex, full, out _);
            }

            var quarterTime = Time(regex, quarter, out _);
            var growth = fullTime.TotalMilliseconds / Math.Max(quarterTime.TotalMilliseconds, 0.5);
            lowest = growth < lowest.Growth ? (growth, quarterTime) : lowest;
            if (growth <= MaxGrowthOnQuadrupling)
            {
                break;
            }
        }

        return lowest;
    }

    // The fastest of three runs, in CPU time of this thread: waiting for a core is not counted, and what load still adds
    // (shared caches) only ever adds, so the minimum is the closest to the real cost.
    private static TimeSpan Time(Regex regex, string input, out Exception? exception)
    {
        exception = null;
        var best = TimeSpan.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var started = ThreadCpuClock.Now();
            exception = Record.Exception(() => regex.Match(input));
            var elapsed = ThreadCpuClock.Between(started, ThreadCpuClock.Now());
            if (exception is not null)
            {
                return elapsed;
            }

            best = elapsed < best ? elapsed : best;
        }

        return best;
    }

    private static EpisodeExpression Lookup(string patternName)
    {
        var index = int.Parse(patternName.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture);
        return patternName[0] == 'E' ? EpisodePatterns.Expressions[index] : EpisodePatterns.MultipleEpisodeExpressions[index];
    }
}
