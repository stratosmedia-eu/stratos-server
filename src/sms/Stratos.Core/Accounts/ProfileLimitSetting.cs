// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Results;
using Stratos.Core.Server;

namespace Stratos.Core.Accounts;

/// <summary>
/// The most profiles one account may have: the server admin's choice (server setting <see cref="Key"/>) or
/// <see cref="Account.DefaultMaxProfiles"/> when there is none (GAPS #44).
/// </summary>
/// <param name="store">The server settings.</param>
public sealed class ProfileLimitSetting(IServerSettingStore store)
{
    /// <summary>The server setting that holds the limit, as a JSON number.</summary>
    public const string Key = "accounts.maxProfiles";

    /// <summary>Checks a limit an admin chose.</summary>
    /// <param name="limit">The limit.</param>
    /// <returns>The limit, or <see cref="AccountErrors.ProfileLimitInvalid"/>.</returns>
    public static Result<int> Validate(int limit) =>
        limit is < 1 or > Account.MaxProfilesCeiling ? AccountErrors.ProfileLimitInvalid : limit;

    /// <summary>Reads the limit in force.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The stored limit, or the default when none is stored or the stored value is not a valid limit.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<int> GetAsync(CancellationToken cancellationToken = default)
    {
        var setting = await store.GetAsync(Key, cancellationToken).ConfigureAwait(false);
        return setting is not null
            && int.TryParse(setting.JsonValue, NumberStyles.None, CultureInfo.InvariantCulture, out var limit)
            && Validate(limit).IsSuccess
                ? limit
                : Account.DefaultMaxProfiles;
    }

    /// <summary>Stores the limit.</summary>
    /// <param name="limit">The limit; checked with <see cref="Validate"/>.</param>
    /// <param name="changedAt">When it changed.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The stored limit, or <see cref="AccountErrors.ProfileLimitInvalid"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<int>> SetAsync(int limit, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
    {
        var valid = Validate(limit);
        if (valid.IsFailure)
        {
            return valid;
        }

        await store.SetAsync(new ServerSetting(Key, limit.ToString(CultureInfo.InvariantCulture)), changedAt, cancellationToken).ConfigureAwait(false);
        return limit;
    }
}
