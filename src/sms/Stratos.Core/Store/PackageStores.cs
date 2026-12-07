// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Store;

/// <summary>Facts about the stores of Orbit that the server knows without asking a database (DECISIONS.md D-05).</summary>
public static class PackageStores
{
    /// <summary>
    /// The identifier of the official store, the signed Stratos catalog. Migration 0023 creates its row; it is the only
    /// store a server has until its admin adds a third-party one. No third-party store is ever preconfigured.
    /// </summary>
    public static readonly Guid OfficialId = new("01990000-0000-7000-8000-000000000001");

    /// <summary>The name of the official store.</summary>
    public const string OfficialName = "Orbit";
}
