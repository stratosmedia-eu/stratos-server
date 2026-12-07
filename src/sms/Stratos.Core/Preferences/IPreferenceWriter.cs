// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Preferences;

/// <summary>Writes preferences at the profile, account and server scope (S7020, CLI-UI-10); the read side is <see cref="IPreferenceResolver"/>.</summary>
public interface IPreferenceWriter
{
    /// <summary>Sets a profile-scope value, replacing the one that is there.</summary>
    /// <param name="accountId">The account the profile belongs to.</param>
    /// <param name="profileId">The profile whose value is set.</param>
    /// <param name="key">The preference key.</param>
    /// <param name="value">The value as text.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when stored; <c>false</c> when the profile does not belong to the account.</returns>
    Task<bool> SetProfileValueAsync(Guid accountId, Guid profileId, string key, string value, CancellationToken cancellationToken = default);

    /// <summary>Sets an account-scope value (the account's default for its profiles), replacing the one that is there.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="key">The preference key.</param>
    /// <param name="value">The value as text.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when stored; <c>false</c> when the account does not exist.</returns>
    Task<bool> SetAccountValueAsync(Guid accountId, string key, string value, CancellationToken cancellationToken = default);

    /// <summary>Sets a server-scope value (the server's default for every account), replacing the one that is there.</summary>
    /// <param name="key">The preference key.</param>
    /// <param name="value">The value as text.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the value is stored.</returns>
    Task SetServerValueAsync(string key, string value, CancellationToken cancellationToken = default);

    /// <summary>Removes a value at one scope, so the next scope's value applies again (a reset).</summary>
    /// <param name="scope">The scope to clear.</param>
    /// <param name="accountId">The account; required for the account and profile scopes, ignored for the server scope.</param>
    /// <param name="profileId">The profile; required for the profile scope, ignored otherwise.</param>
    /// <param name="key">The preference key.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the value is gone (also when there was none, or the profile is not the account's).</returns>
    Task ClearValueAsync(PreferenceScope scope, Guid accountId, Guid? profileId, string key, CancellationToken cancellationToken = default);
}
