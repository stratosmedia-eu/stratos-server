// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.DeviceSignIns;

/// <summary>What one poll of a device sign-in finds (AUTH-07).</summary>
/// <param name="State">The state of the request.</param>
/// <param name="Device">The device, when <paramref name="State"/> is <see cref="DeviceSignInState.Approved"/>.</param>
/// <param name="AccountId">The account that approved it, when <paramref name="State"/> is <see cref="DeviceSignInState.Approved"/>.</param>
public sealed record DeviceSignInPoll(DeviceSignInState State, WaitingDevice? Device = null, Guid AccountId = default);
