// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Net;

/// <summary>
/// Thrown by <see cref="GuardedConnect"/> when no address of a host is allowed. A connect callback cannot
/// return a result, so the failure travels as an exception inside the <see cref="HttpRequestException"/>
/// the handler throws; <see cref="GuardedHttp.SendAsync"/> turns it back into <see cref="NetErrors.AddressBlocked"/>.
/// </summary>
public sealed class OutboundAddressBlockedException : IOException
{
    /// <summary>Creates the exception.</summary>
    public OutboundAddressBlockedException()
        : base(NetErrors.AddressBlocked.Message)
    {
    }
}
