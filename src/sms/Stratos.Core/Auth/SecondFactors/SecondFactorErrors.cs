// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth.SecondFactors;

/// <summary>The errors of the second-factor use cases (2FA-01).</summary>
public static class SecondFactorErrors
{
    /// <summary>Gets the error for an account that already has an authenticator app.</summary>
    public static Error AlreadyEnrolled { get; } = Error.Conflict(
        "secondFactor.alreadyEnrolled",
        "This account already has an authenticator app. Remove it first to enrol another.");
}
