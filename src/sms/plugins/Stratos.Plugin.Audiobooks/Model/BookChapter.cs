// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>A chapter: a named span of the book's timeline, in milliseconds. It may cross from one file into the next.</summary>
/// <param name="Title">The chapter title.</param>
/// <param name="StartMs">Where it starts on the book's timeline.</param>
/// <param name="EndMs">Where it ends on the book's timeline; after <paramref name="StartMs"/>.</param>
public sealed record BookChapter(string Title, long StartMs, long EndMs);
