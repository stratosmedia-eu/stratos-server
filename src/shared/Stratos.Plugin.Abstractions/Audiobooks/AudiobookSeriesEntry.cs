// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Audiobooks;

/// <summary>A book series a book is part of, and where in it the book stands.</summary>
public sealed record AudiobookSeriesEntry
{
    /// <summary>The largest number of characters in a series name.</summary>
    public const int MaxNameLength = 500;

    /// <summary>The largest number of characters in a position.</summary>
    public const int MaxPositionLength = 20;

    /// <summary>Initializes a new instance of the <see cref="AudiobookSeriesEntry"/> class.</summary>
    /// <param name="name">The name of the series. Surrounding white space is removed.</param>
    /// <param name="position">
    /// The position as the publisher writes it (<c>1</c>, <c>2.5</c>, <c>0</c> for a prequel), or <c>null</c> when the
    /// book has none. Kept as text: positions such as <c>1.5</c> or <c>3-4</c> are common and are not numbers to add.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when the name is empty or too long, or the position is blank or too long.</exception>
    public AudiobookSeriesEntry(string name, string? position = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        var trimmed = name.Trim();
        if (trimmed.Length is 0 or > MaxNameLength)
        {
            throw new ArgumentException($"A series name has 1 to {MaxNameLength} characters.", nameof(name));
        }

        var place = position?.Trim();
        if (place is { Length: 0 or > MaxPositionLength })
        {
            throw new ArgumentException($"A series position is null or 1 to {MaxPositionLength} characters.", nameof(position));
        }

        Name = trimmed;
        Position = place;
    }

    /// <summary>Gets the name of the series.</summary>
    public string Name { get; }

    /// <summary>Gets the position of the book in the series, or <c>null</c>.</summary>
    public string? Position { get; }
}
