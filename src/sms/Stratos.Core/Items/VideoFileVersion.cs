// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items;

/// <summary>One version of an item's file, as the library scan last saw it: it changes when the file changes (ENG-04).</summary>
/// <param name="SizeBytes">The file's size in bytes.</param>
/// <param name="ModifiedAt">When the file was last modified, in UTC.</param>
public readonly record struct VideoFileVersion(long SizeBytes, DateTimeOffset ModifiedAt);
