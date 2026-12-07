// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Stratos.Core.Results;

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>
/// What only an audiobook has, beside its item (<c>media_items</c>, kind <c>audiobook</c>): the people and series it is
/// credited to, and its timeline, which is its files in playing order and its chapters on top of them.
/// </summary>
/// <remarks>
/// <para>
/// <b>One timeline.</b> A single M4B is one file with its chapters inside; a folder of MP3 files is several files, often
/// one per chapter. Either way the book is one item and positions are milliseconds on one timeline: file <c>n</c> starts
/// where file <c>n - 1</c> ends (<see cref="GetFileStartMs"/>), and a chapter is a span of that timeline that may cross a
/// file boundary.
/// </para>
/// <para>
/// The timeline is set through <see cref="Create"/> or <see cref="WithTimeline"/>, which check it; everything else is
/// plain data, set with <c>with</c>.
/// </para>
/// </remarks>
public sealed partial record AudiobookDetails
{
    private AudiobookDetails(Guid bookId, Guid libraryId, IReadOnlyList<BookFile> files, IReadOnlyList<BookChapter> chapters)
    {
        BookId = bookId;
        LibraryId = libraryId;
        Files = files;
        Chapters = chapters;
    }

    /// <summary>Gets the book's item.</summary>
    public Guid BookId { get; }

    /// <summary>Gets the library of the book.</summary>
    public Guid LibraryId { get; }

    /// <summary>Gets the subtitle, or <c>null</c>.</summary>
    public string? Subtitle { get; init; }

    /// <summary>Gets the publisher, or <c>null</c>.</summary>
    public string? Publisher { get; init; }

    /// <summary>Gets the published date as <c>YYYY</c>, <c>YYYY-MM</c>, or <c>YYYY-MM-DD</c>, or <c>null</c>.</summary>
    public string? PublishedDate { get; private init; }

    /// <summary>Gets the language of the recording (BCP 47), or <c>null</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets whether the recording is abridged, or <c>null</c> when unknown.</summary>
    public bool? IsAbridged { get; init; }

    /// <summary>Gets the authors in credit order.</summary>
    public IReadOnlyList<Guid> AuthorIds { get; init => field = value ?? []; } = [];

    /// <summary>Gets the narrators in credit order.</summary>
    public IReadOnlyList<Guid> NarratorIds { get; init => field = value ?? []; } = [];

    /// <summary>Gets the book series the book is part of, with its position in each.</summary>
    public IReadOnlyList<BookSeriesEntry> Series { get; init => field = value ?? []; } = [];

    /// <summary>Gets the files in playing order.</summary>
    public IReadOnlyList<BookFile> Files { get; private init; }

    /// <summary>Gets the chapters in order on the book's timeline.</summary>
    public IReadOnlyList<BookChapter> Chapters { get; private init; }

    /// <summary>Gets the length of the whole book: the files' durations added up.</summary>
    public long DurationMs => Files.Sum(file => file.DurationMs);

    /// <summary>Creates the details of a book with its timeline.</summary>
    /// <param name="bookId">The book's item.</param>
    /// <param name="libraryId">Its library.</param>
    /// <param name="files">The files in playing order; at most one is the item's own (<see cref="BookFile.PartId"/> <c>null</c>).</param>
    /// <param name="chapters">The chapters; none when the files have none.</param>
    /// <returns>The details, or the error that says what is wrong with the timeline.</returns>
    public static Result<AudiobookDetails> Create(Guid bookId, Guid libraryId, IReadOnlyList<BookFile> files, IReadOnlyList<BookChapter> chapters) =>
        Check(files, chapters) is { } error ? error : (Result<AudiobookDetails>)new AudiobookDetails(bookId, libraryId, [.. files], [.. chapters]);

    /// <summary>Returns a copy with another timeline, checked as in <see cref="Create"/>.</summary>
    /// <param name="files">The files in playing order.</param>
    /// <param name="chapters">The chapters.</param>
    /// <returns>The copy, or the error that says what is wrong with the timeline.</returns>
    public Result<AudiobookDetails> WithTimeline(IReadOnlyList<BookFile> files, IReadOnlyList<BookChapter> chapters) =>
        Check(files, chapters) is { } error ? error : (Result<AudiobookDetails>)(this with { Files = [.. files], Chapters = [.. chapters] });

    /// <summary>Returns a copy with another published date.</summary>
    /// <param name="publishedDate"><c>YYYY</c>, <c>YYYY-MM</c>, <c>YYYY-MM-DD</c>, or <c>null</c>.</param>
    /// <returns>The copy, or <see cref="AudiobookErrors.InvalidPublishedDate"/>.</returns>
    public Result<AudiobookDetails> WithPublishedDate(string? publishedDate) =>
        publishedDate is null || PublishedDatePattern().IsMatch(publishedDate)
            ? this with { PublishedDate = publishedDate }
            : (Result<AudiobookDetails>)AudiobookErrors.InvalidPublishedDate;

    /// <summary>Gets where one file starts on the book's timeline.</summary>
    /// <param name="index">The file's place in <see cref="Files"/>, from 0.</param>
    /// <returns>The milliseconds of every file before it.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is not a file's.</exception>
    public long GetFileStartMs(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Files.Count);
        return Files.Take(index).Sum(file => file.DurationMs);
    }

    private static Error? Check(IReadOnlyList<BookFile> files, IReadOnlyList<BookChapter> chapters)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(chapters);
        if (files.Count(file => file.PartId is null) > 1 || files.Where(file => file.PartId is not null).DistinctBy(file => file.PartId).Count() != files.Count(file => file.PartId is not null))
        {
            return AudiobookErrors.DuplicateFile;
        }

        if (files.Any(file => file.DurationMs < 0))
        {
            return AudiobookErrors.NegativeDuration;
        }

        // Until the files were read the book has no length, and chapters are not checked against it.
        var durationMs = files.Sum(file => file.DurationMs);
        var previousEndMs = 0L;
        foreach (var chapter in chapters)
        {
            if (string.IsNullOrWhiteSpace(chapter.Title) || chapter.Title.Length > BookText.MaxLength
                || chapter.StartMs < previousEndMs || chapter.EndMs <= chapter.StartMs || (durationMs > 0 && chapter.EndMs > durationMs))
            {
                return AudiobookErrors.InvalidChapter;
            }

            previousEndMs = chapter.EndMs;
        }

        return null;
    }

    [GeneratedRegex(@"^[0-9]{4}(-(0[1-9]|1[0-2])(-(0[1-9]|[12][0-9]|3[01]))?)?\z")]
    private static partial Regex PublishedDatePattern();
}
