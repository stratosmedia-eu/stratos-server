// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Hosting.Server.Features;
using Stratos.Plugin.JellyfinCompat;

namespace Stratos.MediaServer.Plugins;

/// <summary>
/// Warns, once the server listens, when an enabled built-in plugin has a port of its own and none of the
/// server's addresses uses it.
/// </summary>
/// <remarks>
/// The server adds the plugin ports itself only while its addresses are not configured by hand
/// (<c>urls</c>, <c>Kestrel:Endpoints</c>). With hand-written addresses the plugin's routes would otherwise
/// stay unreachable without a word.
/// </remarks>
internal static partial class OwnPortCheck
{
    /// <summary>Logs the warning after the host has started, if it applies.</summary>
    /// <param name="app">The built host.</param>
    public static void Register(WebApplication app) =>
        app.Lifetime.ApplicationStarted.Register(() => Check(app));

    private static void Check(WebApplication app)
    {
        var addresses = app.Services.GetService<Microsoft.AspNetCore.Hosting.Server.IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses;
        if (addresses is null)
        {
            return;
        }

        var catalog = app.Services.GetRequiredService<PluginCatalog>();
        var listening = addresses.Select(GetPort).ToHashSet();
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(OwnPortCheck).FullName!);
        foreach (var port in BuiltInPlugins.GetOwnPorts(catalog, app.Configuration).Where(port => !listening.Contains(port)))
        {
            LogPortNotListened(logger, port, $"{PluginCatalog.SectionName}:{JellyfinCompatPlugin.PluginId}:{nameof(JellyfinCompatOptions.HttpPort)}");
        }
    }

    private static int? GetPort(string address)
    {
        try
        {
            return BindingAddress.Parse(address).Port;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "No address of the server uses port {Port}, so the Jellyfin-compatible API cannot be reached. Add that port to the server's addresses (urls or Kestrel:Endpoints), or change the port with the setting {Setting}.")]
    private static partial void LogPortNotListened(ILogger logger, int port, string setting);
}
