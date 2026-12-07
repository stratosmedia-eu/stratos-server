// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Server;

/// <summary>One server-wide setting as it is stored: a key and its value as JSON text. Never a secret (security.md).</summary>
/// <param name="Key">The key, for example <c>server.timeZone</c>.</param>
/// <param name="JsonValue">The value as JSON (<c>"Europe/Zagreb"</c>, with the quotes).</param>
public sealed record ServerSetting(string Key, string JsonValue);
