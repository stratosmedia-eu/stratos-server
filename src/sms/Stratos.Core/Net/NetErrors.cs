// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Net;

/// <summary>The errors of the guarded outbound fetch. Codes start with <c>net.</c>.</summary>
public static class NetErrors
{
    /// <summary>The code of <see cref="AddressBlocked"/>. Compare with this.</summary>
    public const string AddressBlockedCode = "net.addressBlocked";

    /// <summary>
    /// Gets the error for a host that resolves only to addresses the <see cref="OutboundAddressPolicy"/>
    /// refuses, or for a URL whose literal address is refused.
    /// </summary>
    public static Error AddressBlocked { get; } = Error.Forbidden(
        AddressBlockedCode,
        "The server may not connect to this address.");

    /// <summary>Gets the error for a redirect to a non-http(s) address, or from https to http.</summary>
    public static Error RedirectRefused { get; } = Error.Forbidden(
        "net.redirectRefused",
        "The redirect was refused: only http and https are followed, and never from https to http.");

    /// <summary>Gets the error for an answer that redirects more often than <see cref="GuardedHttp.MaxRedirects"/> allows.</summary>
    public static Error TooManyRedirects { get; } = Error.Unexpected(
        "net.tooManyRedirects",
        $"The address redirected more than {GuardedHttp.MaxRedirects} times.");
}
