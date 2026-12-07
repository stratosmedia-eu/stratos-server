// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Store;

/// <summary>
/// The public keys the official Orbit catalog is signed with, pinned in the server (ORB-01). Configuration cannot change
/// them: a new key arrives with a server release (the rotation plan is in docs/plugins/orbit-format.md).
/// </summary>
/// <remarks>
/// Empty until the owner creates the store key offline and adds its public key here (open question in the ORB-01
/// report); until then the server trusts no official catalog, which is the safe default. Never add a key whose private
/// half is anywhere near this repository, a CI runner, or a test.
/// </remarks>
public static class OfficialCatalogKeys
{
    /// <summary>Gets the pinned keys: during a key change, the old and the new one.</summary>
    public static IReadOnlyList<CatalogKey> Pinned { get; } = [];
}
