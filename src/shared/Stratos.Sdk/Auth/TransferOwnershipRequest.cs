// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// Hands the server's ownership to another server-admin account (SSM-08.3). Body of
/// <c>POST /api/v1/accounts/{id}/transfer-ownership</c>, where <c>{id}</c> is the account that becomes the owner. Only the
/// current owner may send it, and confirms with the owner's own password.
/// </summary>
/// <param name="Password">The current owner's password, exactly as typed.</param>
public sealed record TransferOwnershipRequest(string Password)
{
    /// <summary>Returns a text form without the password.</summary>
    /// <returns>The name of the record with a placeholder.</returns>
    public override string ToString() => $"{nameof(TransferOwnershipRequest)} {{ Password = ***** }}";
}
