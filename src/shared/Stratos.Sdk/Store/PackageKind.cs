// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Store;

/// <summary>What a package of Orbit installs (DECISIONS.md D-05): a plugin for the server, or an app for the clients.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<PackageKind>))]
public enum PackageKind
{
    /// <summary>A plugin; external plugins run out-of-process (D-03).</summary>
    Plugin,

    /// <summary>An app of the Apps section; never runs in the server process.</summary>
    App,
}
