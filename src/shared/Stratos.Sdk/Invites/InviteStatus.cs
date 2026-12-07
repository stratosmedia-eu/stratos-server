// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Invites;

/// <summary>Where an invite stands (PROF-01).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<InviteStatus>))]
public enum InviteStatus
{
    /// <summary>Not used yet, not expired, not revoked: it can be redeemed.</summary>
    Pending,

    /// <summary>Redeemed: the account it created exists (or existed).</summary>
    Redeemed,

    /// <summary>Not used before its expiry.</summary>
    Expired,

    /// <summary>Withdrawn by the server admin before it was used.</summary>
    Revoked,
}
