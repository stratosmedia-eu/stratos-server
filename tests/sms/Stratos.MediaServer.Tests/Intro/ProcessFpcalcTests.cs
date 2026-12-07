// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Runtime.Versioning;
using Stratos.MediaServer.Intro;

namespace Stratos.MediaServer.Tests.Intro;

/// <summary>Tests what <see cref="ProcessFpcalc"/> logs when <c>fpcalc</c> fails.</summary>
public sealed class ProcessFpcalcTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "stratos-fpcalc-" + Guid.CreateVersion7().ToString("N"));

    /// <summary>Removes the test folder.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies a non-zero exit logs the exit code and the stderr with the audio file's path replaced.</summary>
    [Fact]
    [SupportedOSPlatform("linux")]
    public async Task FingerprintAsync_NonZeroExit_LogsExitCodeAndSanitizedStderr()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The fake fpcalc is a shell script.");
        Directory.CreateDirectory(_folder);
        var script = Path.Combine(_folder, "fake-fpcalc");
        await File.WriteAllTextAsync(script, "#!/bin/sh\necho \"cannot read $4\" >&2\nexit 3\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var audio = Path.Combine(_folder, "intro.wav");
        await File.WriteAllBytesAsync(audio, [], TestContext.Current.CancellationToken);
        var logger = new CapturingLogger();
        var fpcalc = new ProcessFpcalc(Options.Create(new IntroOptions { FpcalcPath = script }), logger);

        // Act
        var result = await fpcalc.FingerprintAsync(audio, 10, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(IntroErrors.FpcalcFailed.Code);
        var line = logger.Warnings.Should().ContainSingle().Subject;
        line.Should().Contain("exit code 3").And.Contain("cannot read <audio>");
        IntroErrors.JobText(result.Error).Should().Be("intro.fpcalcFailed (exit 3: cannot read <audio>)");
        line.Should().NotContain(_folder);
    }

    /// <summary>Verifies the logged stderr keeps only its last 500 characters and never a folder path.</summary>
    [Fact]
    public void Sanitize_LongStderrWithPath_KeepsTheLast500CharactersWithoutPaths()
    {
        // Arrange
        var audio = Path.Combine(_folder, "intro.wav");
        var stderr = new string('x', 900) + " reading " + audio + " failed";

        // Act
        var text = ProcessFpcalc.Sanitize(stderr, audio);

        // Assert
        text.Length.Should().Be(500);
        text.Should().EndWith("reading <audio> failed");
        text.Should().NotContain(_folder);
    }

    /// <summary>Collects the Warning messages written to it.</summary>
    private sealed class CapturingLogger : ILogger<ProcessFpcalc>
    {
        /// <summary>The formatted Warning messages, in order.</summary>
        public List<string> Warnings { get; } = [];

        /// <inheritdoc/>
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc/>
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc/>
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}
