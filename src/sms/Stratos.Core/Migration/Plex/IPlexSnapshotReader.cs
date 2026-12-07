// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Migration.Plex;

/// <summary>Reads a copy of a Plex library database (MIG-01.2). Plex is closed source: the reader knows its tables from our own study (PLEX-R1) and never writes.</summary>
public interface IPlexSnapshotReader
{
    /// <summary>Reads the data the importer needs.</summary>
    /// <param name="databasePath">The copy of Plex's <c>library.db</c>. Never the live file.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The snapshot, or <see cref="PlexImportErrors.DatabaseUnreadable"/> / <see cref="PlexImportErrors.SchemaUnknown"/>.</returns>
    Task<Result<PlexSnapshot>> ReadAsync(string databasePath, CancellationToken cancellationToken = default);
}
