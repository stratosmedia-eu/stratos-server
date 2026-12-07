// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>The body of <c>PUT /api/v1/system/remote-admin</c>: switches the admin app's lock of remote administration (D-37).</summary>
/// <param name="Enabled">The new position of the switch.</param>
public sealed record SetRemoteAdminRequest(bool Enabled);
