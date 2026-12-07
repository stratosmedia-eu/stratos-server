// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Database.Testing;

/// <summary>One column of the schema, as a provider's catalog describes it.</summary>
public sealed class SchemaColumn
{
    /// <summary>Gets or sets the name of the table.</summary>
    public string TableName { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the column.</summary>
    public string ColumnName { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the column accepts NULL.</summary>
    public bool IsNullable { get; set; }
}
