// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>
/// The body of <c>POST /api/v1/system/storage/test</c>: asks the server whether it can read a location,
/// before the location is saved as a library root. Server admins only.
/// </summary>
/// <param name="Kind">Where the root is stored.</param>
/// <param name="Location">
/// The location in the form of its kind: an absolute path for <see cref="StorageKind.Local"/>, an
/// <c>smb://host/share/folder</c> URL without credentials for <see cref="StorageKind.Smb"/>.
/// </param>
/// <param name="UserName">The user name for a network share. Leave it out to try guest access.</param>
/// <param name="Password">The password of that user. Sent in the body only, never in a URL.</param>
/// <param name="Domain">The domain or workgroup of the user, when the share's server needs one.</param>
/// <remarks>
/// <see cref="ToString"/> leaves the user name and the password out, so the request can be logged safely.
/// </remarks>
public sealed record StorageTestRequest(
    StorageKind Kind,
    string Location,
    string? UserName = null,
    string? Password = null,
    string? Domain = null)
{
    /// <summary>Returns a text form without the credentials.</summary>
    /// <returns>The kind and the location, and whether credentials were given.</returns>
    public override string ToString()
        => $"{nameof(StorageTestRequest)} {{ {nameof(Kind)} = {Kind}, {nameof(Location)} = {Location}, Credentials = {(UserName is null ? "none" : "***")} }}";
}
