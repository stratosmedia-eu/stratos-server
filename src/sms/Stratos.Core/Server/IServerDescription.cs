// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Server;

/// <summary>What this server says about itself to anything that has to present it: its identifier, name, and version.</summary>
/// <remarks>Implemented by the host. Plugins that add an API surface (the Jellyfin-compatible API) read it from here.</remarks>
public interface IServerDescription
{
    /// <summary>Gets the permanent identifier of this server, created with its identity at first boot.</summary>
    Guid Id { get; }

    /// <summary>Gets the name the admin gave the server.</summary>
    string Name { get; }

    /// <summary>Gets the version of the server software, without build metadata.</summary>
    string Version { get; }
}
