// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Ebooks.Reading;

/// <summary>Why an ebook file could not be read. Scan-side only, never shown to a client.</summary>
public static class EbookErrors
{
    /// <summary>The file is not a readable EPUB or PDF (broken, hostile, or another format with that extension).</summary>
    public static Error Malformed { get; } = Error.Unprocessable("ebooks.malformed", "The file is not a readable EPUB or PDF.");

    /// <summary>The book has no cover image.</summary>
    public static Error NoCover { get; } = Error.NotFound("ebooks.noCover", "The book has no cover image.");

    /// <summary>The file could not be read now (the share is away); the stage is retried later.</summary>
    public static Error FileUnreadable { get; } = Error.Unexpected("ebooks.fileUnreadable", "The book file cannot be read now.");

    /// <summary>The book's root is no longer in its library.</summary>
    public static Error RootMissing { get; } = Error.Unexpected("ebooks.rootMissing", "The book's library root is gone.");
}
