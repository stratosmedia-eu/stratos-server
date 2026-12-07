// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The body of <c>POST /api/v1/auth/device/check</c>: a signed-in app asks which device waits behind a user code,
/// before it approves (<see cref="DeviceSignInPendingDto"/>).
/// </summary>
/// <param name="UserCode">The code the device shows; case, spaces and dashes do not matter (<see cref="DeviceUserCode"/>).</param>
public sealed record DeviceSignInCheckRequest(string UserCode);
