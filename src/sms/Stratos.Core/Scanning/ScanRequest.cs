// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Scanning;

/// <summary>What one library scan should do.</summary>
/// <param name="LibraryId">The library to scan.</param>
/// <param name="Mode">Incremental (the default) or full.</param>
/// <param name="AcceptMassMissing">
/// <c>true</c> when the server admin confirmed that the files really are gone: the mass-missing guard (LIB-03.6) then
/// lets the scan mark them missing. Never set by scheduled scans or the file watcher.
/// </param>
/// <param name="RootId">Only this root of the library; <c>null</c> for all of them.</param>
/// <param name="Folder">
/// Only this folder of <paramref name="RootId"/> and what is below it (a <c>StoragePath</c>), for the file watcher
/// (LIB-04); <c>null</c> for the whole root. Files outside it are neither looked at nor marked missing.
/// </param>
public sealed record ScanRequest(Guid LibraryId, ScanMode Mode = ScanMode.Incremental, bool AcceptMassMissing = false, Guid? RootId = null, string? Folder = null);
