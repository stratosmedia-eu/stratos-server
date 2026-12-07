// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Server;

/// <summary>Reads and writes one server-wide setting at a time (the <c>server_settings</c> table). Never a secret (security.md).</summary>
public interface IServerSettingStore
{
    /// <summary>Reads a setting.</summary>
    /// <param name="key">The key, for example <c>admin.remote</c>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The setting, or <c>null</c> when it was never written.</returns>
    Task<ServerSetting?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Writes a setting, replacing the value it had.</summary>
    /// <param name="setting">The key and its value as JSON text.</param>
    /// <param name="changedAt">When it changed.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the value is stored.</returns>
    Task SetAsync(ServerSetting setting, DateTimeOffset changedAt, CancellationToken cancellationToken = default);
}
