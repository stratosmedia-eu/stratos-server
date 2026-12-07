// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Audiobooks.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Audiobooks.Tests.Scanning;

/// <summary>Tests for <see cref="AudiobookItemResolver"/>: which book a file belongs to, and its part number.</summary>
public sealed class AudiobookItemResolverTests
{
    /// <summary>Verifies the book title and part number read from a file's path.</summary>
    /// <param name="path">The file's path below the root.</param>
    /// <param name="title">The book it belongs to.</param>
    /// <param name="part">Its part number, or <c>0</c> for none.</param>
    [Theory]
    [InlineData("Dune.m4b", "Dune", 0)]
    [InlineData("Frank Herbert/Dune/Dune.m4b", "Dune", 1)]
    [InlineData("Frank Herbert/Dune/01 - Prologue.mp3", "Dune", 1)]
    [InlineData("Frank Herbert/Dune/12 Chapter Twelve.mp3", "Dune", 12)]
    [InlineData("Frank Herbert/Dune/CD 2/03.mp3", "Dune", 3)]
    [InlineData("Frank Herbert/Dune/Disc02/track.mp3", "Dune", 1)]
    [InlineData("Terry Pratchett/Discworld/01 The Colour of Magic/part 1.mp3", "01 The Colour of Magic", 1)]
    public async Task ResolveAsync_AudioFile_FindsBookAndPart(string path, string title, int part)
    {
        // Act
        var resolution = await new AudiobookItemResolver().ResolveAsync(new ScanEntry(path, isDirectory: false), TestContext.Current.CancellationToken);

        // Assert
        var book = resolution.Should().BeOfType<ItemResolution>().Subject;
        book.Item.Kind.Should().Be(ItemKind.Audiobook);
        book.Item.Title.Should().Be(title);
        book.PartNumber.Should().Be(part == 0 ? null : part);
        book.Item.Parent.Should().BeNull();
    }

    /// <summary>Verifies that folders and files other than audio are not books.</summary>
    /// <param name="path">The entry's path.</param>
    /// <param name="isDirectory">Whether it is a folder.</param>
    [Theory]
    [InlineData("Frank Herbert/Dune", true)]
    [InlineData("Frank Herbert/Dune/cover.jpg", false)]
    public async Task ResolveAsync_NotAnAudioFile_ReturnsNull(string path, bool isDirectory)
    {
        // Act
        var resolution = await new AudiobookItemResolver().ResolveAsync(new ScanEntry(path, isDirectory), TestContext.Current.CancellationToken);

        // Assert
        resolution.Should().BeNull();
    }
}
