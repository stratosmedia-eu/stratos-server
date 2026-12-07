// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The device and app a session belongs to. Sent at sign-in; the server lists it under the account's
/// devices and ties refresh and stream tokens to it.
/// </summary>
/// <param name="DeviceId">
/// An identifier the client generates once at first launch (UUIDv7) and keeps for the lifetime of the installation.
/// </param>
/// <param name="Name">A name the user recognizes, for example "Living room TV".</param>
/// <param name="Client">The client application, for example "Stratos Media Player".</param>
/// <param name="ClientVersion">The version of the client application.</param>
public sealed record DeviceInfoDto(Guid DeviceId, string Name, string Client, string ClientVersion);
