// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Storage;

/// <summary>The space of a storage root, in bytes (LIB-10).</summary>
/// <param name="FreeBytes">The free space.</param>
/// <param name="TotalBytes">The total space.</param>
public sealed record StorageSpace(long FreeBytes, long TotalBytes);
