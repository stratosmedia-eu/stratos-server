// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Stratos.Core.Accounts;

namespace Stratos.Core.Auth.SignIns;

/// <summary>
/// The start token of a device sign-in (GAPS #126, PROF-11): it opens one profile on that sign-in at an app start without
/// its PIN, which was checked once when the token was issued. One per sign-in; only the hash is stored.
/// </summary>
/// <param name="SignInId">The sign-in the token belongs to; it counts for no other.</param>
/// <param name="ProfileId">The profile it opens.</param>
/// <param name="TokenHash">The SHA-256 hash of the token (<see cref="RefreshTokenSecret.Hash"/>).</param>
/// <param name="ProfileStamp">
/// The profile's state the token was issued under (<see cref="StampOf"/>): a token counts only while the profile's PIN and
/// account-admin right are still the same, even in the moment before a change's clean-up has removed it.
/// </param>
/// <param name="CreatedAt">When it was issued.</param>
public sealed record StartProfileToken(Guid SignInId, Guid ProfileId, byte[] TokenHash, byte[] ProfileStamp, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// Makes the stamp of a profile's state that a start token depends on: a SHA-256 of its PIN hash (none, or the stored
    /// Argon2id hash) and its account-admin right. Any PIN set, change or removal, and any change of the right, changes it.
    /// </summary>
    /// <param name="profile">The profile as it is now.</param>
    /// <returns>The stamp.</returns>
    public static byte[] StampOf(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var text = string.Create(CultureInfo.InvariantCulture, $"{profile.PinHash ?? string.Empty}\n{profile.IsAccountAdmin}");
        return SHA256.HashData(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Returns a text form without the hash.</summary>
    /// <returns>The sign-in and the profile.</returns>
    public override string ToString() =>
        $"{nameof(StartProfileToken)} {{ {nameof(SignInId)} = {SignInId}, {nameof(ProfileId)} = {ProfileId}, {nameof(CreatedAt)} = {CreatedAt:O} }}";
}
