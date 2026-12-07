// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Audiobooks.Scanning;

namespace Stratos.Plugin.Audiobooks.Tests.Scanning;

/// <summary>Tests for <see cref="AudiobookScanner"/>.</summary>
public sealed class AudiobookScannerTests
{
    /// <summary>Verifies what the scanner does with each kind of entry.</summary>
    /// <param name="path">The entry's path below the root.</param>
    /// <param name="isDirectory">Whether it is a folder.</param>
    /// <param name="expected">The decision.</param>
    [Theory]
    [InlineData("Frank Herbert", true, ScanDecision.Descend)]
    [InlineData("Frank Herbert/Dune/Dune.m4b", false, ScanDecision.Resolve)]
    [InlineData("Frank Herbert/Dune/01 - Prologue.MP3", false, ScanDecision.Resolve)]
    [InlineData("Frank Herbert/Dune/cover.jpg", false, ScanDecision.Skip)]
    [InlineData("Frank Herbert/Dune/Dune.cue", false, ScanDecision.Skip)]
    [InlineData(".trash", true, ScanDecision.Skip)]
    [InlineData("Dune/._01.mp3", false, ScanDecision.Skip)]
    [InlineData("@eaDir", true, ScanDecision.Skip)]
    public async Task InspectAsync_Entry_DecidesByKind(string path, bool isDirectory, ScanDecision expected)
    {
        // Act
        var decision = await new AudiobookScanner().InspectAsync(new ScanEntry(path, isDirectory), TestContext.Current.CancellationToken);

        // Assert
        decision.Should().Be(expected);
    }
}
