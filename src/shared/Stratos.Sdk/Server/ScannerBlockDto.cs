// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>A temporary block of a caller that probed the server or ran into the sign-in limit. Holds no address.</summary>
/// <param name="Key">The key to clear the block with.</param>
/// <param name="Reason"><c>trap</c> (a probe path) or <c>signin</c> (the sign-in rate limit).</param>
/// <param name="BlockedAt">When the block began, UTC.</param>
/// <param name="ExpiresAt">When it ends, UTC.</param>
public sealed record ScannerBlockDto(string Key, string Reason, DateTimeOffset BlockedAt, DateTimeOffset ExpiresAt);
