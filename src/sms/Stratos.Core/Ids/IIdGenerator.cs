// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Ids;

/// <summary>
/// Creates the identifiers of new entities. Every primary key is generated in the application,
/// never by the database (DECISIONS.md D-09).
/// </summary>
public interface IIdGenerator
{
    /// <summary>Creates a new identifier.</summary>
    /// <returns>A UUIDv7. Identifiers created later sort after earlier ones (to the millisecond).</returns>
    Guid NewId();
}
