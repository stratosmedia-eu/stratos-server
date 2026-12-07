// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>The health of one library root, as the storage places list shows it (LIB-10).</summary>
/// <param name="LibraryId">The library the root belongs to.</param>
/// <param name="LibraryName">The library's name.</param>
/// <param name="RootId">The root.</param>
/// <param name="Online"><c>false</c> while the root is known to be offline.</param>
/// <param name="OfflineSince">When the root went offline; omitted when it is online.</param>
/// <param name="LastScanAt">When the root was last scanned; omitted when it never was.</param>
/// <param name="FreeBytes">The free space; omitted when the storage cannot say (for example some SMB servers).</param>
/// <param name="TotalBytes">The total space; omitted when the storage cannot say.</param>
public sealed record StorageRootHealthDto(
    Guid LibraryId,
    string LibraryName,
    Guid RootId,
    bool Online,
    DateTimeOffset? OfflineSince = null,
    DateTimeOffset? LastScanAt = null,
    long? FreeBytes = null,
    long? TotalBytes = null);
