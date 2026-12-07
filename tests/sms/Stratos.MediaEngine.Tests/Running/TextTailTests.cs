// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tests the ring buffer that keeps the end of FFmpeg's error output.</summary>
public sealed class TextTailTests
{
    /// <summary>Verifies that text within the capacity is kept whole.</summary>
    [Fact]
    public void Append_WithinCapacity_KeepsEverything()
    {
        // Arrange
        var tail = new TextTail(10);

        // Act
        tail.Append("abc");
        tail.Append("def");

        // Assert
        tail.ToString().Should().Be("abcdef");
        tail.Dropped.Should().BeFalse();
    }

    /// <summary>Verifies that only the last characters are kept when the text grows past the capacity, across wrap-arounds.</summary>
    [Fact]
    public void Append_PastCapacity_KeepsTheEnd()
    {
        // Arrange
        var tail = new TextTail(5);

        // Act
        tail.Append("abc");
        tail.Append("defg");
        tail.Append("hi");

        // Assert
        tail.ToString().Should().Be("efghi");
        tail.Dropped.Should().BeTrue();
    }

    /// <summary>Verifies that one piece longer than the capacity keeps its own end.</summary>
    [Fact]
    public void Append_PieceLongerThanCapacity_KeepsItsEnd()
    {
        // Arrange
        var tail = new TextTail(4);
        tail.Append("xy");

        // Act
        tail.Append("0123456789");

        // Assert
        tail.ToString().Should().Be("6789");
        tail.Dropped.Should().BeTrue();
    }

    /// <summary>Verifies that a megabyte of output keeps the memory of the capacity only.</summary>
    [Fact]
    public void Append_ManyChunks_StaysBounded()
    {
        // Arrange
        var tail = new TextTail(1024);
        var chunk = new string('x', 1000) + "\n";

        // Act
        for (var i = 0; i < 1000; i++)
        {
            tail.Append(chunk);
        }

        tail.Append("last line");

        // Assert
        tail.ToString().Should().HaveLength(1024).And.EndWith("x\nlast line");
    }
}
