// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace Stratos.Core.Database;

/// <summary>Rejects a <see cref="DatabaseOptions"/> without a connection string.</summary>
internal sealed class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, DatabaseOptions options) =>
        string.IsNullOrWhiteSpace(options.ConnectionString)
            ? ValidateOptionsResult.Fail($"Database:ConnectionString is required for the provider '{options.Provider}'.")
            : ValidateOptionsResult.Success;
}
