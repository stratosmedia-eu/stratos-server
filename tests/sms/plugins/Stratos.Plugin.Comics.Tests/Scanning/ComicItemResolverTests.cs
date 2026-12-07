// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Comics.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Comics.Tests.Scanning;

/// <summary>Tests for <see cref="ComicScanner"/> and <see cref="ComicItemResolver"/>.</summary>
public sealed class ComicItemResolverTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the issue, its number, and its series folder read from a path.</summary>
    /// <param name="path">The file's path.</param>
    /// <param name="series">The series folder, or empty for none.</param>
    /// <param name="number">The number, or <c>-1</c> for none.</param>
    [Theory]
    [InlineData("Saga/Saga 054 (2018) (Digital).cbz", "Saga", 54)]
    [InlineData("Saga/Saga #12.cbr", "Saga", 12)]
    [InlineData("One Piece/One Piece v03.cb7", "One Piece", 3)]
    [InlineData("One Piece/One Piece Vol. 101 (2022).cbz", "One Piece", 101)]
    [InlineData("Watchmen.cbz", "", -1)]
    [InlineData("Lone Wolf/Lone Wolf and Cub (1987).cbt", "Lone Wolf", -1)]
    public async Task ResolveAsync_ComicFile_FindsIssueNumberAndSeries(string path, string series, int number)
    {
        // Act
        var resolution = await new ComicItemResolver().ResolveAsync(new ScanEntry(path, isDirectory: false), Cancel);

        // Assert
        var issue = resolution.Should().BeOfType<ItemResolution>().Subject;
        issue.Item.Kind.Should().Be(ItemKind.ComicIssue);
        issue.Item.IndexNumber.Should().Be(number < 0 ? null : number);
        if (series.Length == 0)
        {
            issue.Item.Parent.Should().BeNull();
        }
        else
        {
            issue.Item.Parent.Should().Be(new ItemIdentity(ItemKind.ComicSeries, series));
        }
    }

    /// <summary>Verifies what the scanner does with each kind of entry.</summary>
    /// <param name="path">The entry's path.</param>
    /// <param name="isDirectory">Whether it is a folder.</param>
    /// <param name="expected">The decision.</param>
    [Theory]
    [InlineData("Saga", true, ScanDecision.Descend)]
    [InlineData("Saga/Saga 01.CBZ", false, ScanDecision.Resolve)]
    [InlineData("Saga/cover.jpg", false, ScanDecision.Skip)]
    [InlineData("Saga/.hidden.cbz", false, ScanDecision.Skip)]
    public async Task InspectAsync_Entry_DecidesByKind(string path, bool isDirectory, ScanDecision expected)
    {
        // Act
        var decision = await new ComicScanner().InspectAsync(new ScanEntry(path, isDirectory), Cancel);

        // Assert
        decision.Should().Be(expected);
    }
}
