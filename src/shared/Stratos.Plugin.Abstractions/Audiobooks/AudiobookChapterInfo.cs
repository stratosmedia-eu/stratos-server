// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Audiobooks;

/// <summary>One chapter of an audiobook: a named span of the book's timeline, which may run across files.</summary>
public sealed record AudiobookChapterInfo
{
    /// <summary>The largest number of characters in a chapter title.</summary>
    public const int MaxTitleLength = 500;

    /// <summary>Initializes a new instance of the <see cref="AudiobookChapterInfo"/> class.</summary>
    /// <param name="title">The chapter title. Surrounding white space is removed.</param>
    /// <param name="startMs">Where the chapter starts on the book's timeline, in milliseconds.</param>
    /// <param name="endMs">Where it ends, in milliseconds; after <paramref name="startMs"/>.</param>
    /// <exception cref="ArgumentException">Thrown when the title is empty or too long, or the span is negative or empty.</exception>
    public AudiobookChapterInfo(string title, long startMs, long endMs)
    {
        ArgumentNullException.ThrowIfNull(title);
        var trimmed = title.Trim();
        if (trimmed.Length is 0 or > MaxTitleLength)
        {
            throw new ArgumentException($"A chapter title has 1 to {MaxTitleLength} characters.", nameof(title));
        }

        if (startMs < 0 || endMs <= startMs)
        {
            throw new ArgumentException("A chapter starts at 0 or later and ends after it starts.", nameof(endMs));
        }

        Title = trimmed;
        StartMs = startMs;
        EndMs = endMs;
    }

    /// <summary>Gets the chapter title.</summary>
    public string Title { get; }

    /// <summary>Gets where the chapter starts on the book's timeline, in milliseconds.</summary>
    public long StartMs { get; }

    /// <summary>Gets where the chapter ends on the book's timeline, in milliseconds.</summary>
    public long EndMs { get; }
}
