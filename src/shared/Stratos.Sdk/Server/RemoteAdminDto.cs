// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// Remote administration as the admin app shows it (D-37): the switch the app controls, and whether the server's
/// configuration file allows remote administration at all. A remote request also needs a second factor in its sign-in.
/// </summary>
/// <param name="Enabled">Whether the admin app's switch is on.</param>
/// <param name="AllowedByConfiguration">Whether <c>Stratos:Admin:AllowRemote</c> is set in the server's configuration; no API changes it.</param>
public sealed record RemoteAdminDto(bool Enabled, bool AllowedByConfiguration);
