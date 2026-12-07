// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Stratos.Plugin.Abstractions;

/// <summary>
/// The entry point of a plugin: it describes itself and registers its services.
/// </summary>
/// <remarks>
/// <para>
/// <b>Life cycle (v1).</b> The server creates one instance of every plugin it ships with, through the
/// public parameterless constructor, reads <see cref="Descriptor"/>, and calls
/// <see cref="ConfigureServices"/> on the enabled ones while it starts. There is no load, unload, or
/// reload while the server runs: enabling or disabling a plugin takes effect at the next start
/// (DECISIONS.md D-03).
/// </para>
/// <para>
/// <b>What a plugin registers.</b> A domain provider registers the contracts of its media type
/// (<see cref="Scanning.IMediaScanner"/>, <see cref="Scanning.IItemResolver"/>, its
/// <see cref="Metadata.IMetadataProvider"/>s). Any plugin may register implementations of extension
/// points (<see cref="Extensions.IExtension"/>) that it or another plugin defines.
/// </para>
/// <para>
/// <b>Database tables.</b> A plugin that stores data ships SQL migrations by the convention in
/// <see cref="Migrations.PluginMigrations"/>; the server finds and runs them.
/// </para>
/// </remarks>
public interface IStratosPlugin
{
    /// <summary>
    /// Gets the plugin's description. It must be the same on every call and must not depend on configuration:
    /// the server reads it before it decides whether the plugin is enabled.
    /// </summary>
    PluginDescriptor Descriptor { get; }

    /// <summary>
    /// Registers the plugin's services. Called once, at server start, and only when the plugin is enabled.
    /// </summary>
    /// <remarks>
    /// This is a registration-time hook, not a start-up hook: only add registrations. Do not build a service
    /// provider, open files or connections, or start work here; the server is not running yet. Work that
    /// belongs to start-up goes into a registered hosted service.
    /// </remarks>
    /// <param name="services">The server's service collection.</param>
    /// <param name="configuration">
    /// The plugin's own configuration section, <c>Plugins:&lt;id&gt;</c>. A plugin is never handed the
    /// server's whole configuration, which holds secrets that are not the plugin's.
    /// </param>
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}
