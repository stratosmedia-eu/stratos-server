// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Audiobooks.Model;

namespace Stratos.Plugin.Audiobooks.Enrichment;

internal sealed record BookFileTags(string? Title, string? Album, IReadOnlyList<string> Authors, IReadOnlyList<string> Narrators, string? Series, string? SeriesPosition, IReadOnlyList<BookChapter> Chapters)
{
    internal static BookFileTags Empty { get; } = new(null, null, [], [], null, null, []);
}
