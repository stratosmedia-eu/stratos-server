// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The body of <c>POST /api/v1/auth/device</c>: a TV (or another device without a keyboard) asks to be signed in by a
/// phone or a browser that is already signed in (AUTH-07, DECISIONS.md D-42).
/// </summary>
/// <param name="Device">The device that wants to sign in. The approving phone shows its name.</param>
public sealed record DeviceSignInStartRequest(DeviceInfoDto Device);
