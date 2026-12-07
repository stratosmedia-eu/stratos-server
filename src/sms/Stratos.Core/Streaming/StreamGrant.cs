// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming;

/// <summary>What a valid stream token allows (GLOSSARY: stream token): one item, for one profile, on one device.</summary>
/// <param name="ItemId">The item whose file may be read.</param>
/// <param name="ProfileId">The profile that is watching; the visibility filter is applied for it on every request.</param>
/// <param name="DeviceId">The device of the sign-in the token was issued to.</param>
/// <param name="SignInId">The sign-in; when it ends (sign-out, password change, account disabled), the token stops working.</param>
/// <param name="ExpiresAt">When the token stops working.</param>
public sealed record StreamGrant(Guid ItemId, Guid ProfileId, Guid DeviceId, Guid SignInId, DateTimeOffset ExpiresAt);
