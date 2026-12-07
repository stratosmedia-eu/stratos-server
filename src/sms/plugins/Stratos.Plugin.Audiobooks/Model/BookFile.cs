// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>One file of an audiobook in playing order (a single M4B has one; a folder of MP3 files has one per file).</summary>
/// <param name="PartId">
/// The further file of the item (<c>media_item_parts</c>) this is, or <c>null</c> for the item's own file (the first one
/// the scan found, which is not necessarily the first to play).
/// </param>
/// <param name="DurationMs">How long the file plays, in milliseconds; 0 until the file was read.</param>
public sealed record BookFile(Guid? PartId, long DurationMs);
