// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>The device that waits behind a user code, as the approving app shows it (<c>POST /api/v1/auth/device/check</c>).</summary>
/// <param name="DeviceName">The name the device gives itself ("Living room TV").</param>
/// <param name="Client">The app on the device.</param>
/// <param name="ClientVersion">The app's version.</param>
/// <param name="ExpiresAt">When the request stops working, in UTC.</param>
/// <param name="SecondFactorRequired">Whether approving needs the code of the account's authenticator app.</param>
/// <param name="OutsideHomeNetwork"><c>true</c> when the device asked from outside the home network (D-37); omitted otherwise. Information for the approver, never a block.</param>
public sealed record DeviceSignInPendingDto(string DeviceName, string Client, string ClientVersion, DateTimeOffset ExpiresAt, bool SecondFactorRequired, bool? OutsideHomeNetwork = null);
