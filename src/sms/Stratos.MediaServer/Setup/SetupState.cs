// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Setup;
using Stratos.MediaServer.Health;

namespace Stratos.MediaServer.Setup;

/// <summary>
/// Answers "does this server still need its first-run setup?" for the public endpoints, without asking the
/// database again once the answer is "no": a server that has an account never goes back.
/// </summary>
/// <param name="store">Knows whether an account exists.</param>
/// <param name="migrations">Tells whether the schema is there to ask.</param>
internal sealed class SetupState(ISetupStore store, MigrationState migrations)
{
    private volatile bool _completed;

    /// <summary>Tells whether the server is known to need its setup.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// <c>true</c> while the server has no account; <c>false</c> once it has one, and also while the migrations
    /// have not finished (nothing can be set up then).
    /// </returns>
    public async ValueTask<bool> IsRequiredAsync(CancellationToken cancellationToken = default)
    {
        if (_completed || !migrations.IsCompleted)
        {
            return false;
        }

        _completed = await store.IsCompletedAsync(cancellationToken).ConfigureAwait(false);
        return !_completed;
    }
}
