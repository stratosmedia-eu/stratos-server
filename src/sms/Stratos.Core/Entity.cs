// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core;

/// <summary>
/// The base of the domain objects that have their own identity (an account, a profile, a library, an item).
/// The identifier is set once, when the object is created, and never changes.
/// </summary>
public abstract class Entity
{
    /// <summary>Initializes the entity with its identifier.</summary>
    /// <param name="id">The unique identifier of the entity.</param>
    protected Entity(Guid id)
    {
        Id = id;
    }

    /// <summary>Gets the unique identifier of the entity.</summary>
    public Guid Id { get; }
}
