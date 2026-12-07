// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Net;

namespace Stratos.Core.Auth.DeviceSignIns;

/// <summary>A device that waits for its sign-in to be approved (AUTH-07).</summary>
/// <param name="DeviceId">The install's Device ID (D-20).</param>
/// <param name="Name">The name the device gives itself, checked by <see cref="SignIns.Device.Check"/>.</param>
/// <param name="Client">The app on the device.</param>
/// <param name="ClientVersion">The app's version.</param>
/// <param name="Caller">Where the device asked from, for the remote sign-in rule (NET1-04).</param>
/// <param name="ExpiresAt">When the request stops working, in UTC.</param>
/// <param name="OutsideHomeNetwork">Whether the device asked from outside the home network as the administration port counts it (D-37); information for the approver, never a block.</param>
public sealed record WaitingDevice(Guid DeviceId, string Name, string Client, string ClientVersion, CallerOrigin Caller, DateTimeOffset ExpiresAt, bool OutsideHomeNetwork = false);
