// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Ebooks.Model;

/// <summary>The kind of file an ebook is. Stored in lower case (<c>epub</c>, <c>pdf</c>).</summary>
public enum BookFormat
{
    /// <summary>An EPUB (2 or 3): a ZIP archive with an OPF package document.</summary>
    Epub,

    /// <summary>A PDF document.</summary>
    Pdf,
}
