// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;

namespace Stratos.Core.Database;

/// <summary>
/// One database provider the host can choose: its configuration name and the call that registers its
/// services (DECISIONS.md D-15).
/// </summary>
/// <param name="Name">The value of <c>Database:Provider</c> that selects this provider (<c>sqlite</c>, <c>postgres</c>).</param>
/// <param name="Register">Registers the provider's connection factory, repositories, and query services.</param>
public sealed record DatabaseProviderRegistration(string Name, Action<IServiceCollection> Register);
