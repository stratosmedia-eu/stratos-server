// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Sdk.Libraries;

/// <summary>
/// One place a library reads its files from.
/// </summary>
/// <param name="Kind">Where the root is stored.</param>
/// <param name="Location">
/// The location in the form of its kind: an absolute path for <see cref="StorageKind.Local"/>, an
/// <c>smb://</c> URL without credentials for <see cref="StorageKind.Smb"/>.
/// </param>
/// <param name="Id">
/// The identifier of the root, set by the server. Responses carry it; requests ignore it: a requested root
/// with the same kind and location as an existing one keeps that root's identifier.
/// </param>
/// <param name="OfflineSince">
/// Set by the server: since when the root cannot be reached (NSRC-05). Omitted while it is reachable; requests ignore it.
/// </param>
/// <param name="LastSeenAt">Set by the server: when the root was last reached by a scan. Omitted before the first one.</param>
/// <param name="LastScanAt">Set by the server: when the last scan of the whole root finished. Omitted before the first one.</param>
/// <param name="HasCredentials">
/// Set by the server: <c>true</c> when a logon is stored for the root; omitted (<c>false</c>) otherwise. Requests ignore it. The logon itself is never sent back.
/// </param>
/// <param name="Logon">
/// Request only: the user name and password to store for an <see cref="StorageKind.Smb"/> root, replacing a stored logon.
/// Omitted keeps the root's stored logon. Ignored for a local root. Responses never carry it.
/// </param>
/// <param name="RemoveLogon">
/// Request only (omitted in responses): <c>true</c> deletes the root's stored logon. Not allowed together with <paramref name="Logon"/>.
/// </param>
public sealed record LibraryRootDto(
    StorageKind Kind,
    string Location,
    Guid? Id = null,
    DateTimeOffset? OfflineSince = null,
    DateTimeOffset? LastSeenAt = null,
    DateTimeOffset? LastScanAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool HasCredentials = false,
    RootLogonDto? Logon = null,
    bool? RemoveLogon = null);
