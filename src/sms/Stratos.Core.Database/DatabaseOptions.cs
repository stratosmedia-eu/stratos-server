// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Database;

/// <summary>The <c>Database</c> configuration section: which database provider runs and how it connects.</summary>
public sealed class DatabaseOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Database";

    /// <summary>
    /// The provider used when the configuration names none: SQLite, which needs nothing installed and
    /// nothing configured (DECISIONS.md D-15).
    /// </summary>
    public const string DefaultProvider = "sqlite";

    /// <summary>Gets or sets the name of the database provider (<c>sqlite</c> or <c>postgres</c>).</summary>
    public string Provider { get; set; } = DefaultProvider;

    /// <summary>
    /// Gets or sets the connection string in the provider's own format. When it holds a password it is a
    /// secret: it comes from an environment variable or a mounted file, never from <c>appsettings.json</c>
    /// (security.md). SQLite needs none: the host then points it at a file in the data directory.
    /// </summary>
    public string ConnectionString { get; set; } = string.Empty;
}
