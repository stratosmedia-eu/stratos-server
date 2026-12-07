// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Ffmpeg;

namespace Stratos.MediaEngine.Tests.Ffmpeg;

/// <summary>Tests the real process runner with the test executable itself, which exists wherever the tests run.</summary>
public sealed class ProcessToolRunnerTests
{
    /// <summary>Verifies that an executable that does not exist gives <c>null</c> instead of an exception.</summary>
    [Fact]
    public async Task RunAsync_ExecutableMissing_ReturnsNull()
    {
        // Arrange
        var runner = new ProcessToolRunner();
        var missing = Path.Combine(Path.GetTempPath(), "stratos-no-such-tool-" + Guid.CreateVersion7().ToString("N"));

        // Act
        var output = await runner.RunAsync(missing, ["-version"], TestContext.Current.CancellationToken);

        // Assert
        output.Should().BeNull();
    }

    /// <summary>Verifies that the standard output of a real process is captured (its exit code is the test platform's own business).</summary>
    [Fact]
    public async Task RunAsync_TestExecutableHelp_ReturnsStandardOutput()
    {
        // Arrange
        var runner = new ProcessToolRunner();
        var self = Environment.ProcessPath!;

        // Act
        var output = await runner.RunAsync(self, ["--help"], TestContext.Current.CancellationToken);

        // Assert
        output.Should().NotBeNull();
        output!.StandardOutput.Trim().Should().NotBeEmpty();
    }
}
