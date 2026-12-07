// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using System.Globalization;
using Microsoft.Extensions.Options;
using Stratos.Core.Results;
using Stratos.Core.Server;
using Stratos.MediaServer.Health;

namespace Stratos.MediaServer.Security;

/// <summary>
/// The scanner switch and the block duration as they are right now: the admin's choice (server settings) when there is one,
/// else the configuration (SEC-08). The values are cached; <see cref="EnsureLoadedAsync"/> reads them once the database answers.
/// </summary>
/// <param name="options">The configuration.</param>
/// <param name="store">The server settings.</param>
/// <param name="clock">The clock.</param>
/// <param name="migrations">Whether the database is ready; until then the configuration holds.</param>
internal sealed class ScannerSettings(IOptions<ScannerOptions> options, IServerSettingStore store, TimeProvider clock, MigrationState migrations)
{
    /// <summary>The longest block an admin can choose, in days.</summary>
    public const int MaxBlockDays = 9999;

    /// <summary>The server setting that holds the switch.</summary>
    public const string EnabledKey = "security.scanners.enabled";

    /// <summary>The server setting that holds the block duration in days.</summary>
    public const string BlockDaysKey = "security.scanners.blockDays";

    private volatile bool _loaded;
    private volatile bool _enabled = options.Value.Enabled;
    private volatile int _blockDays = options.Value.BlockDays;

    /// <summary>Gets a value indicating whether the traps and blocks are on.</summary>
    public bool Enabled => _enabled;

    /// <summary>Gets how many days a trapped caller is blocked; 0 means until removed.</summary>
    public int BlockDays => _blockDays;

    /// <summary>Checks a duration.</summary>
    /// <param name="blockDays">The days chosen.</param>
    /// <returns>The days, or a validation error.</returns>
    public static Result<int> Validate(int blockDays) =>
        blockDays is < 0 or > MaxBlockDays
            ? Error.Validation("scannerSettings.blockDaysInvalid", "The block duration must be from 0 to 9999 days (0 = until removed).")
            : blockDays;

    /// <summary>Reads the stored choice once.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the values are known.</returns>
    public async ValueTask EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded || !migrations.IsCompleted)
        {
            return;
        }

        try
        {
            if (await store.GetAsync(EnabledKey, cancellationToken).ConfigureAwait(false) is { JsonValue: { } enabled } && bool.TryParse(enabled, out var on))
            {
                _enabled = on;
            }

            if (await store.GetAsync(BlockDaysKey, cancellationToken).ConfigureAwait(false) is { JsonValue: { } days }
                && int.TryParse(days, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && Validate(number).IsSuccess)
            {
                _blockDays = number;
            }

            _loaded = true;
        }
        catch (DbException)
        {
            // The database is not migrated yet (the first requests of a start): the configuration holds until the next request tries again.
        }
    }

    /// <summary>Stores the admin's choice.</summary>
    /// <param name="enabled">Whether the traps and blocks are on.</param>
    /// <param name="blockDays">A duration that <see cref="Validate"/> accepted.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the choice is stored and in use.</returns>
    public async Task SetAsync(bool enabled, int blockDays, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        await store.SetAsync(new ServerSetting(EnabledKey, enabled ? "true" : "false"), now, cancellationToken).ConfigureAwait(false);
        await store.SetAsync(new ServerSetting(BlockDaysKey, blockDays.ToString(CultureInfo.InvariantCulture)), now, cancellationToken).ConfigureAwait(false);
        _enabled = enabled;
        _blockDays = blockDays;
        _loaded = true;
    }
}
