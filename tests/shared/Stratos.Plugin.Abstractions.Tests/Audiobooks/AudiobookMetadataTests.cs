// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Audiobooks;
using Stratos.Plugin.Abstractions.Metadata;

namespace Stratos.Plugin.Abstractions.Tests.Audiobooks;

/// <summary>Tests for the audiobook extension point's data: <see cref="AudiobookMetadata"/> and its parts (ABK-01).</summary>
public sealed class AudiobookMetadataTests
{
    /// <summary>Verifies that empty metadata knows nothing, so an enricher sets only what it knows.</summary>
    [Fact]
    public void Empty_Default_HasEmptyListsAndItem()
    {
        // Act
        var metadata = AudiobookMetadata.Empty with { Narrators = ["Ray Porter"] };

        // Assert
        metadata.Authors.Should().BeEmpty();
        metadata.Narrators.Should().Equal("Ray Porter");
        metadata.Series.Should().BeEmpty();
        metadata.Chapters.Should().BeEmpty();
        metadata.Item.Should().Be(ItemMetadata.Empty);
    }

    /// <summary>Verifies that a series entry trims its name and position and keeps the position as text.</summary>
    [Fact]
    public void SeriesEntry_Values_AreTrimmed()
    {
        // Act
        var entry = new AudiobookSeriesEntry("  The Expanse ", " 2.5 ");

        // Assert
        entry.Name.Should().Be("The Expanse");
        entry.Position.Should().Be("2.5");
    }

    /// <summary>Verifies that a series entry without a name, or with a blank position, is refused.</summary>
    /// <param name="name">The series name.</param>
    /// <param name="position">The position.</param>
    [Theory]
    [InlineData(" ", "1")]
    [InlineData("The Expanse", " ")]
    [InlineData("The Expanse", "123456789012345678901")]
    public void SeriesEntry_InvalidValues_Throw(string name, string position)
    {
        // Act
        var act = () => new AudiobookSeriesEntry(name, position);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies that a chapter needs a title and a span that starts at 0 or later and is not empty.</summary>
    /// <param name="title">The title.</param>
    /// <param name="startMs">Its start.</param>
    /// <param name="endMs">Its end.</param>
    /// <param name="valid">Whether it is taken.</param>
    [Theory]
    [InlineData("Prologue", 0, 1, true)]
    [InlineData("Prologue", 10, 10, false)]
    [InlineData("Prologue", -1, 10, false)]
    [InlineData(" ", 0, 10, false)]
    public void ChapterInfo_Values_AreChecked(string title, long startMs, long endMs, bool valid)
    {
        // Act
        var act = () => new AudiobookChapterInfo(title, startMs, endMs);

        // Assert
        if (valid)
        {
            act.Should().NotThrow();
        }
        else
        {
            act.Should().Throw<ArgumentException>();
        }
    }
}
