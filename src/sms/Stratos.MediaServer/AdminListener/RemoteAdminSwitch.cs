// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Server;

namespace Stratos.MediaServer.AdminListener;

/// <summary>
/// The switch in the admin app for remote administration (D-37), stored as the server setting <see cref="Key"/>.
/// Off unless a server admin switched it on from the home network.
/// </summary>
/// <param name="store">The server settings.</param>
/// <param name="clock">The clock, for the time of a change.</param>
internal sealed class RemoteAdminSwitch(IServerSettingStore store, TimeProvider clock)
{
    /// <summary>The key of the setting.</summary>
    public const string Key = "admin.remote";

    /// <summary>Reads whether the switch is on.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> only when the setting holds the JSON value <c>true</c>.</returns>
    public async Task<bool> IsOnAsync(CancellationToken cancellationToken = default) =>
        await store.GetAsync(Key, cancellationToken).ConfigureAwait(false) is { JsonValue: "true" };

    /// <summary>Switches remote administration on or off.</summary>
    /// <param name="on">The new position.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the setting is stored.</returns>
    public Task SetAsync(bool on, CancellationToken cancellationToken = default) =>
        store.SetAsync(new ServerSetting(Key, on ? "true" : "false"), clock.GetUtcNow(), cancellationToken);
}
