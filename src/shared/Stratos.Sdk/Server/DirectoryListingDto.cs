// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// The answer of <c>GET /api/v1/system/directories</c>: the folders inside one folder of the server, so that a server
/// admin can pick a library root. Server admins only. Files are never listed.
/// </summary>
/// <param name="Path">
/// The folder that was listed, in the server's normal form. Empty when the server lists its drives (Windows, no path
/// given).
/// </param>
/// <param name="Directories">The folders inside it, ordered by name without regard to case.</param>
/// <param name="Parent">The folder above, to go up one level. Omitted at the top of a drive or of the file system.</param>
public sealed record DirectoryListingDto(string Path, IReadOnlyList<DirectoryEntryDto> Directories, string? Parent = null);
