// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Ebooks.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Ebooks.Tests.Scanning;

/// <summary>Tests for <see cref="EbookScanner"/> and <see cref="EbookItemResolver"/>.</summary>
public sealed class EbookScanningTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies what the scanner does with each kind of entry.</summary>
    /// <param name="path">The entry's path.</param>
    /// <param name="isDirectory">Whether it is a folder.</param>
    /// <param name="expected">The decision.</param>
    [Theory]
    [InlineData("Pratchett", true, ScanDecision.Descend)]
    [InlineData("Pratchett/The Colour of Magic.epub", false, ScanDecision.Resolve)]
    [InlineData("Andrić/Na Drini ćuprija.PDF", false, ScanDecision.Resolve)]
    [InlineData("Pratchett/cover.jpg", false, ScanDecision.Skip)]
    [InlineData("Pratchett/book.mobi", false, ScanDecision.Skip)]
    [InlineData(".calibre", true, ScanDecision.Skip)]
    public async Task InspectAsync_Entry_DecidesByKind(string path, bool isDirectory, ScanDecision expected)
    {
        // Act
        var decision = await new EbookScanner().InspectAsync(new ScanEntry(path, isDirectory), Cancel);

        // Assert
        decision.Should().Be(expected);
    }

    /// <summary>Verifies that each file is one book titled by its name.</summary>
    [Fact]
    public async Task ResolveAsync_Epub_IsABookTitledByItsName()
    {
        // Act
        var resolution = await new EbookItemResolver().ResolveAsync(new ScanEntry("Pratchett/The_Colour_of_Magic.epub", false), Cancel);

        // Assert
        var book = resolution.Should().BeOfType<ItemResolution>().Subject;
        book.Item.Kind.Should().Be(ItemKind.Book);
        book.Item.Title.Should().Be("The Colour of Magic");
        book.Item.Parent.Should().BeNull();
        (await new EbookItemResolver().ResolveAsync(new ScanEntry("Pratchett/notes.txt", false), Cancel)).Should().BeNull();
    }
}
