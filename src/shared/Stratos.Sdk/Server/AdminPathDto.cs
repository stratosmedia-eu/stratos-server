// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>The path the web admin is served at (SEC-08.4).</summary>
/// <param name="Path">The path without slashes, or <c>null</c> for a server set up before the choice existed, which still serves <c>/admin</c>.</param>
public sealed record AdminPathDto(string? Path = null);
