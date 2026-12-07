// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Manifests;

/// <summary>
/// Where an external plugin runs (DECISIONS.md D-17): on the server, on the workers that hold the files, or both. File
/// work runs where the files are.
/// </summary>
[Flags]
public enum PluginRunsOn
{
    /// <summary>Not a valid value on its own; a manifest names at least one role.</summary>
    None = 0,

    /// <summary>On the server, next to the database and the online metadata (the default for metadata providers).</summary>
    Server = 1,

    /// <summary>On every worker that has the plugin, next to the files it reads.</summary>
    Worker = 2,
}
