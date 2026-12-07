// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Libraries;

/// <summary>
/// Where a library root is stored (DECISIONS.md D-11).
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<StorageKind>))]
public enum StorageKind
{
    /// <summary>A path on the server's own file system, including host mounts.</summary>
    Local,

    /// <summary>An SMB share the server connects to itself (<c>smb://host/share/path</c>). Not available in Phase 1.</summary>
    Smb,
}
