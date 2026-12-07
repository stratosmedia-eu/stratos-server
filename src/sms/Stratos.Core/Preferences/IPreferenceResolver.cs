// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Preferences;

/// <summary>
/// Resolves a preference through the defaults chain: the profile's value, else the account's, else the server's
/// (SEAMS-01; the table is <c>preferences</c>).
/// </summary>
/// <remarks>A seam without an implementation yet: the settings card that implements it may still change its shape.</remarks>
public interface IPreferenceResolver
{
    /// <summary>Gets the value that applies to a profile.</summary>
    /// <param name="accountId">The account the profile belongs to.</param>
    /// <param name="profileId">The profile, or <c>null</c> for the account's own value.</param>
    /// <param name="key">The preference key, for example <c>subtitles.language</c>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The value and the scope that set it, or <c>null</c> when no scope sets the key.</returns>
    Task<ResolvedPreference?> ResolveAsync(Guid accountId, Guid? profileId, string key, CancellationToken cancellationToken = default);
}
