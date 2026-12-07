// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Results;
using Stratos.Core.Server;

namespace Stratos.Core.Setup;

/// <summary>Stores the outcome of the first-run setup: the first admin account and the wizard's settings, together or not at all.</summary>
public interface ISetupStore
{
    /// <summary>The setting key that marks a completed setup; its value is the time of completion.</summary>
    const string CompletedAtKey = "setup.completedAt";

    /// <summary>Tells whether the server is set up, which it is as soon as any account exists.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the setup endpoints are closed.</returns>
    Task<bool> IsCompletedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the admin account and the settings in one transaction, if and only if the server has no account
    /// yet. Of several callers at the same moment exactly one succeeds.
    /// </summary>
    /// <param name="admin">The first account, with its admin profile.</param>
    /// <param name="settings">The settings of the wizard. A setting that already exists is replaced.</param>
    /// <param name="completedAt">The time of completion, stored under <see cref="CompletedAtKey"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="SetupErrors.AlreadyCompleted"/> with nothing stored.</returns>
    Task<Result> CompleteAsync(Account admin, IReadOnlyList<ServerSetting> settings, DateTimeOffset completedAt, CancellationToken cancellationToken = default);
}
