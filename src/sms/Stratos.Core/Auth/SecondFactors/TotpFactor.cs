// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SecondFactors;

/// <summary>An account's authenticator app (a <c>second_factors</c> row of kind <c>totp</c>).</summary>
/// <param name="Id">The factor's ID.</param>
/// <param name="AccountId">The account.</param>
/// <param name="ProtectedSecret">The secret, encrypted by the host (Data Protection); never the plain secret.</param>
/// <param name="LastUsedStep">The step of the last accepted code, or <c>null</c> when none was accepted yet.</param>
/// <param name="CreatedAt">When it was enrolled.</param>
public sealed record TotpFactor(Guid Id, Guid AccountId, byte[] ProtectedSecret, long? LastUsedStep, DateTimeOffset CreatedAt);
