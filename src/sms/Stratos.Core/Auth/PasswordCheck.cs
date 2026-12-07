// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth;

/// <summary>The outcome of <see cref="IPasswordHasher.Verify"/>.</summary>
public enum PasswordCheck
{
    /// <summary>The password is wrong, or the hash is missing or unreadable.</summary>
    Failed,

    /// <summary>The password is right.</summary>
    Success,

    /// <summary>The password is right, and the stored hash uses weaker parameters than today's: store a new hash.</summary>
    SuccessRehashNeeded,
}
