// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The body of <c>POST /api/v1/auth/device/approve</c>: a signed-in app approves or refuses a waiting device. The device
/// is signed in to the caller's account.
/// </summary>
/// <param name="UserCode">The code the device shows; case, spaces and dashes do not matter (<see cref="DeviceUserCode"/>).</param>
/// <param name="Allow"><c>true</c> to sign the device in, <c>false</c> to refuse it.</param>
/// <param name="SecondFactorCode">
/// The current code of the account's authenticator app. Needed to approve when the account has a second factor
/// (DECISIONS.md D-34); not needed to refuse.
/// </param>
/// <remarks><see cref="ToString"/> leaves the second-factor code out, so the request can be logged safely.</remarks>
public sealed record DeviceSignInApprovalRequest(string UserCode, bool Allow, string? SecondFactorCode = null)
{
    /// <summary>Returns a text form without the second-factor code.</summary>
    /// <returns>The record's members, with the second-factor code replaced by a placeholder.</returns>
    public override string ToString()
        => $"{nameof(DeviceSignInApprovalRequest)} {{ {nameof(UserCode)} = {UserCode}, {nameof(Allow)} = {Allow}, "
            + $"{nameof(SecondFactorCode)} = {(SecondFactorCode is null ? "(none)" : "***")} }}";
}
