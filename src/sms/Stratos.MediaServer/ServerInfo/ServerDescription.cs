// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using Microsoft.Extensions.Options;
using Stratos.Core.Server;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Identity;

namespace Stratos.MediaServer.ServerInfo;

/// <summary>The host's <see cref="IServerDescription"/>: identity, configured name, and assembly version.</summary>
/// <param name="options">The server options, for the name.</param>
/// <param name="identity">The server identity, for the identifier.</param>
internal sealed class ServerDescription(IOptions<StratosOptions> options, IServerIdentity identity) : IServerDescription
{
    private static readonly string _version = ReadVersion();

    /// <inheritdoc/>
    public Guid Id => identity.Id;

    /// <inheritdoc/>
    public string Name => ServerNaming.Resolve(options.Value.ServerName, Environment.MachineName);

    /// <inheritdoc/>
    public string Version => _version;

    private static string ReadVersion()
    {
        var assembly = typeof(ServerDescription).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = informational ?? assembly.GetName().Version?.ToString(3) ?? "0.0.0";

        // The SDK appends "+<commit>" to the informational version; clients want the plain version.
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }
}
