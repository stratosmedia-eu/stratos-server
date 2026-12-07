// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;

namespace Stratos.MediaServer.Network;

/// <summary>What the forwarding headers of one request say.</summary>
/// <param name="For">
/// The client and the proxies in between, in header order (the original client first, the nearest proxy's peer last).
/// An entry is <c>null</c> where the header holds no address (<c>unknown</c>, an obfuscated name, or garbage).
/// </param>
/// <param name="Proto">The scheme the nearest proxy was called with, or <c>null</c> when the header does not say.</param>
/// <param name="Host">The host name the nearest proxy was called with, or <c>null</c> when the header does not say.</param>
internal sealed record ForwardedValues(IReadOnlyList<IPAddress?> For, string? Proto, string? Host);
