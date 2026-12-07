// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Database.Testing;

/// <summary>The kind of schema rule a statement broke.</summary>
public enum ViolationKind
{
    /// <summary>A unique index or a primary key.</summary>
    Unique,

    /// <summary>A foreign key.</summary>
    ForeignKey,

    /// <summary>A <c>CHECK</c> constraint.</summary>
    Check,

    /// <summary>A <c>NOT NULL</c> column.</summary>
    NotNull,
}

/// <summary>The schema rule a failed statement broke, in terms every database provider can report.</summary>
/// <param name="Kind">The kind of rule.</param>
/// <param name="Constraint">The name the migrations give the rule, or <c>null</c> when the database does not say.</param>
public sealed record ConstraintViolation(ViolationKind Kind, string? Constraint);
