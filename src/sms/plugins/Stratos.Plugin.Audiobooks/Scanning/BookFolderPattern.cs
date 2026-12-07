// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Stratos.Plugin.Audiobooks.Scanning;

/// <summary>What the folders above an audiobook say about it (ABK-02.2).</summary>
/// <param name="Title">The book's title.</param>
/// <param name="Author">The author, or <c>null</c> when the path does not name one.</param>
/// <param name="Series">The series, or <c>null</c>.</param>
/// <param name="SeriesPosition">The book's place in the series (`3`, or `2.5`), or <c>null</c>.</param>
public sealed record BookFolderGuess(string Title, string? Author, string? Series, decimal? SeriesPosition);

/// <summary>
/// Guesses author, series and title from a book's folder path, the layouts audiobook libraries use: <c>Author/Title</c>,
/// <c>Author/Series/Title</c>, <c>Author/Series/3 - Title</c>, and a title folder <c>Author - Title</c>. A guess only fills
/// what tags leave empty; embedded tags win (ABK-02.2).
/// </summary>
public static partial class BookFolderPattern
{
    /// <summary>Guesses from the folders of a book, outermost first (the library root is not included).</summary>
    /// <param name="folders">The folder names from the root down to the book's own folder.</param>
    /// <returns>The guess, or <c>null</c> when there is no folder.</returns>
    public static BookFolderGuess? Guess(IReadOnlyList<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        if (folders.Count == 0 || string.IsNullOrWhiteSpace(folders[^1]))
        {
            return null;
        }

        var (title, position) = SplitPosition(folders[^1].Trim());
        string? author = null;
        string? series = null;
        if (folders.Count >= 3)
        {
            author = folders[^3].Trim();
            series = folders[^2].Trim();
        }
        else if (folders.Count == 2)
        {
            author = folders[0].Trim();
        }
        else if (AuthorDashTitle().Match(title) is { Success: true } both)
        {
            author = both.Groups[1].Value.Trim();
            title = both.Groups[2].Value.Trim();
        }

        return new BookFolderGuess(title, Empty(author), Empty(series), series is null ? null : position);
    }

    private static (string Title, decimal? Position) SplitPosition(string name)
    {
        if (LeadingPosition().Match(name) is { Success: true } match
            && decimal.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var position))
        {
            return (match.Groups[2].Value.Trim(), position);
        }

        return (name, null);
    }

    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    // "3 - Title", "03. Title", "Book 2 - Title", "2.5 - Title".
    [GeneratedRegex(@"^(?:book\s+|vol(?:ume)?\.?\s+)?([0-9]{1,3}(?:\.[0-9]{1,2})?)\s*[-.:]\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeadingPosition();

    [GeneratedRegex(@"^(.{2,}?)\s+-\s+(.{2,})$", RegexOptions.CultureInvariant)]
    private static partial Regex AuthorDashTitle();
}
