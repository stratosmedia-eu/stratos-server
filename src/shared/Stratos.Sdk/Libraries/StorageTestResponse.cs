// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>
/// The answer of <c>POST /api/v1/system/storage/test</c>: whether the server could read the location.
/// </summary>
/// <param name="Reachable"><c>true</c> when the server listed the location.</param>
/// <param name="HasCredentials">
/// <c>true</c> when the test logged on with a user name and password, <c>false</c> for guest access and
/// local folders. The credentials themselves are never returned.
/// </param>
/// <param name="EntryCount">How many files and folders the location holds directly. Only when it was reachable.</param>
/// <param name="ErrorCode">
/// Why the location could not be read, as a stable code: <c>storage.offline</c>,
/// <c>storage.credentialsRejected</c>, <c>storage.accessDenied</c>, … Only when it was not reachable.
/// </param>
/// <param name="Message">The same reason as a sentence for the server admin. Only when it was not reachable.</param>
public sealed record StorageTestResponse(
    bool Reachable,
    bool HasCredentials,
    int? EntryCount = null,
    string? ErrorCode = null,
    string? Message = null);
