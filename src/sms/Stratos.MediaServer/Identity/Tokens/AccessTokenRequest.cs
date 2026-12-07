// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>What an access token states about its holder.</summary>
/// <param name="AccountId">The account the token is issued to.</param>
/// <param name="ProfileId">The active profile, or <c>null</c> before a profile is chosen.</param>
/// <param name="Role">The account's role.</param>
/// <param name="SessionId">The refresh-token family of this sign-in.</param>
/// <param name="SecondFactor">
/// Whether this sign-in passed a second factor (D-34). The token then says so in <c>amr</c>; remote administration
/// requires it (D-37). Only the token of the sign-in that passed the second factor carries it: a refresh or a profile switch
/// never does (ADMNET-01g.4), so remote administration lasts at most one access token (15 minutes) per second-factor sign-in,
/// the short session of D-37. No sign-in sets it yet: the second-factor step of the sign-in is a later card.
/// </param>
internal readonly record struct AccessTokenRequest(Guid AccountId, Guid? ProfileId, UserRole Role, Guid SessionId, bool SecondFactor = false);
