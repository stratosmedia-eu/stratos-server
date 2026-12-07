// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// The admin account the first-run setup created. The caller signs in with the e-mail address and password it sent.
/// </summary>
/// <param name="AccountId">The identifier of the account.</param>
/// <param name="ProfileId">The identifier of the admin's profile.</param>
/// <param name="AdminPath">The path the web admin is served at from now on, without slashes.</param>
public sealed record SetupAdminResponse(Guid AccountId, Guid ProfileId, string? AdminPath = null);
