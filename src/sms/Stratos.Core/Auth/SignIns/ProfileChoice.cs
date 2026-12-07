// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Auth.SignIns;

/// <summary>The profile a signed-in device has chosen, for its new access token.</summary>
/// <param name="AccountId">The account.</param>
/// <param name="ProfileId">The chosen profile.</param>
/// <param name="Role">What the profile may manage.</param>
/// <param name="SignInId">The sign-in.</param>
public sealed record ProfileChoice(Guid AccountId, Guid ProfileId, UserRole Role, Guid SignInId);
