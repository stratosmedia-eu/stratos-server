// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Identity;

/// <summary>What a server key signs (D-39, PQ-02). Each purpose has exactly one active key in the key ring.</summary>
internal enum KeyPurpose
{
    /// <summary>Access tokens (JWT, <c>alg: EdDSA</c>).</summary>
    Token = 0,

    /// <summary>Stream tokens in media URLs.</summary>
    Stream = 1,

    /// <summary>Audit trail checkpoints (AUD-02).</summary>
    Checkpoint = 2,

    /// <summary>Catalogs and packages this server signs.</summary>
    Catalog = 3,
}
