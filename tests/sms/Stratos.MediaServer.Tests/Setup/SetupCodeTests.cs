// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Setup;
using Stratos.MediaServer.Tests.Identity;

namespace Stratos.MediaServer.Tests.Setup;

/// <summary>Tests the one-time setup code: its file, its form, its 30 minutes, and how it is compared.</summary>
public sealed partial class SetupCodeTests : IDisposable
{
    private static readonly DateTimeOffset _start = new(2026, 10, 12, 18, 0, 0, TimeSpan.Zero);
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
    private readonly ManualTimeProvider _time = new(_start);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_dataDir))
        {
            Directory.Delete(_dataDir, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that announcing writes the same code to the log and to a file only the server's account can read,
    /// in three groups of four characters without look-alikes, and that both say until when it works.
    /// </summary>
    [Fact]
    public void Announce_NewServer_WritesTheCodeAndItsLifetimeToTheLogAndToAPrivateFile()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        using var loggers = LoggerFactory.Create(builder => builder.AddProvider(logs));
        var code = Create(loggers.CreateLogger<SetupCode>());

        // Act
        code.Announce();

        // Assert
        var lines = File.ReadAllLines(code.FilePath);
        CodeForm().IsMatch(lines[0]).Should().BeTrue();
        lines[1].Should().Contain("2026-10-12 18:30 UTC").And.Contain("Restart the server");
        var entry = logs.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().Contain(lines[0]).And.Contain("30 minutes").And.Contain("18:30 UTC").And.Contain("restart the server").And.Contain(code.FilePath);
        code.ExpiresAt.Should().Be(_start.AddMinutes(30));
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(code.FilePath).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>Verifies that the code works for 30 minutes and not a second longer, and that asking again does not renew it.</summary>
    [Fact]
    public void Matches_AfterThirtyMinutes_NoLongerAcceptsTheCode()
    {
        // Arrange
        var code = Create();
        code.Announce();
        var written = ReadCode(code);

        // Act
        _time.Advance(SetupCode.Lifetime - TimeSpan.FromSeconds(1));
        var justBefore = code.Matches(written);
        var expiredJustBefore = code.IsExpired;
        _time.Advance(TimeSpan.FromSeconds(1));
        var atTheEnd = code.Matches(written);
        code.Announce();

        // Assert
        justBefore.Should().BeTrue();
        expiredJustBefore.Should().BeFalse();
        atTheEnd.Should().BeFalse();
        code.IsExpired.Should().BeTrue();
        ReadCode(code).Should().Be(written, "only a restart creates a new code");
        code.Matches(ReadCode(code)).Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a restart creates a new code with a new 30 minutes, replaces the file, and makes the code of
    /// the earlier start worthless, also when someone put text of their own into the file.
    /// </summary>
    /// <param name="left">What the file holds when the server starts again: the old code, nothing, or a code someone chose.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AAAA-BBBB-CCCC")]
    public void Announce_AfterARestart_CreatesANewCodeAndTheOldOneIsWorthless(string? left)
    {
        // Arrange
        var first = Create();
        first.Announce();
        var old = ReadCode(first);
        if (left is not null)
        {
            File.WriteAllText(first.FilePath, left);
        }

        // Act
        _time.Advance(TimeSpan.FromHours(2));
        var restarted = Create();
        restarted.Announce();

        // Assert
        var current = ReadCode(restarted);
        CodeForm().IsMatch(current).Should().BeTrue();
        current.Should().NotBe(old).And.NotBe(left);
        restarted.Matches(current).Should().BeTrue();
        restarted.Matches(old).Should().BeFalse();
        restarted.Matches(left).Should().BeFalse();
        restarted.ExpiresAt.Should().Be(_start.AddHours(2) + SetupCode.Lifetime);
    }

    /// <summary>Verifies that the code is accepted the way people type it, and that nothing else is.</summary>
    [Fact]
    public void Matches_TypedVariantsAndWrongCodes_AcceptsOnlyTheCode()
    {
        // Arrange
        var code = Create();
        code.Announce();
        var written = ReadCode(code);
        var plain = written.Replace("-", string.Empty, StringComparison.Ordinal);
        var wrong = (plain[0] == 'A' ? 'B' : 'A') + plain[1..];

        // Assert
        code.Matches(written).Should().BeTrue();
        code.Matches(plain.ToLowerInvariant()).Should().BeTrue();
        code.Matches($" {written.Replace('-', ' ')} ").Should().BeTrue();
        code.Matches(wrong).Should().BeFalse();
        code.Matches(plain[..^1]).Should().BeFalse();
        code.Matches(string.Empty).Should().BeFalse();
        code.Matches(null).Should().BeFalse();
        code.Matches(new string('A', 10_000)).Should().BeFalse();
    }

    /// <summary>
    /// Verifies that retiring deletes the file, twice without an error, and that afterwards nothing matches and no new
    /// code or file appears: a server that is set up has no setup code.
    /// </summary>
    [Fact]
    public void Retire_AfterTheSetup_DeletesTheFileAndNothingMatchesAnyMore()
    {
        // Arrange
        var code = Create();
        code.Announce();
        var written = ReadCode(code);

        // Act
        code.Retire();
        code.Retire();

        // Assert
        code.Matches(written).Should().BeFalse();
        code.Matches(string.Empty).Should().BeFalse();
        code.IsExpired.Should().BeTrue();
        File.Exists(code.FilePath).Should().BeFalse();
    }

    [GeneratedRegex("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$")]
    private static partial Regex CodeForm();

    private static string ReadCode(SetupCode code) => File.ReadLines(code.FilePath).First();

    private SetupCode Create(ILogger<SetupCode>? logger = null) =>
        new(Options.Create(new StratosOptions { DataDir = _dataDir }), _time, logger ?? NullLogger<SetupCode>.Instance);
}
