// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.MediaServer.AdminListener;

/// <summary>The host's <see cref="IAdminNetworkRule"/>: the same test <see cref="AdminListenerGate"/> applies on the administration port.</summary>
/// <param name="options">The administration options.</param>
internal sealed class AdminNetworkRule(IOptions<AdminListenerOptions> options) : IAdminNetworkRule
{
    /// <inheritdoc/>
    public bool IsAdminNetwork(CallerOrigin caller)
    {
        ArgumentNullException.ThrowIfNull(caller);

        return AdminListenerGate.IsHomeNetwork(caller, options.Value);
    }
}
