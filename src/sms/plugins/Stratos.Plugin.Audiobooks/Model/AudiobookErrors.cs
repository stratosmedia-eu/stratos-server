// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>Why an audiobook's details cannot be stored. Raised by the scan stages that build them, never shown to a client.</summary>
public static class AudiobookErrors
{
    /// <summary>Two files of the book are the same file, or more than one is the item's own file.</summary>
    public static Error DuplicateFile { get; } = Error.Validation("audiobooks.duplicateFile", "A file appears more than once in the book.");

    /// <summary>A file has a negative duration.</summary>
    public static Error NegativeDuration { get; } = Error.Validation("audiobooks.negativeDuration", "A file's duration cannot be negative.");

    /// <summary>A chapter is empty, overlaps the one before it, or lies past the end of the book.</summary>
    public static Error InvalidChapter { get; } = Error.Validation(
        "audiobooks.invalidChapter", "Chapters have a title, follow one another without overlapping, and end within the book.");

    /// <summary>A published date is not <c>YYYY</c>, <c>YYYY-MM</c>, or <c>YYYY-MM-DD</c>.</summary>
    public static Error InvalidPublishedDate { get; } = Error.Validation("audiobooks.invalidPublishedDate", "A published date is YYYY, YYYY-MM, or YYYY-MM-DD.");
}
