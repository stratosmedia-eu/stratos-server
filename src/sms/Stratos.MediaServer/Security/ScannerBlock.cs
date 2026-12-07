// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Security;

/// <summary>One temporary block, as the admin sees it. Holds a keyed hash of the address, never the address.</summary>
/// <param name="Id">The short identifier of the block (the start of the hash).</param>
/// <param name="Reason">Why the caller was flagged: <c>trap</c> or <c>signin</c>.</param>
/// <param name="BlockedAt">When the block began.</param>
/// <param name="ExpiresAt">When it ends.</param>
internal sealed record ScannerBlock(string Id, string Reason, DateTimeOffset BlockedAt, DateTimeOffset ExpiresAt);
