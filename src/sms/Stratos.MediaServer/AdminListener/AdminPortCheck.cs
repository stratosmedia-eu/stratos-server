// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.AdminListener;

/// <summary>
/// Warns, once the server listens, when no address uses the administration port (hand-written <c>urls</c> or
/// <c>Kestrel:Endpoints</c>), and, in a container, that a port mapping without the client's address makes every caller
/// look local (ADMNET-01g.5): the server cannot tell such a forwarder from a caller on the home network.
/// </summary>
internal static partial class AdminPortCheck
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

        var port = app.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AdminPortCheck).FullName!);
        if (!addresses.Any(address => GetPort(address) == port))
        {
            LogPortNotListened(logger, port);
        }

        if (IsInContainer(app.Services.GetRequiredService<IConfiguration>()))
        {
            LogForwarderWarning(logger, port);
        }
    }

    /// <summary>Tells whether the server runs in a container, by the variable the .NET container images set.</summary>
    /// <param name="configuration">The configuration, which includes the environment variables.</param>
    /// <returns><c>true</c> when <c>DOTNET_RUNNING_IN_CONTAINER</c> is <c>true</c>.</returns>
    internal static bool IsInContainer(IConfiguration configuration) =>
        string.Equals(configuration["DOTNET_RUNNING_IN_CONTAINER"] ?? Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase);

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

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "No address of the server uses the administration port {Port}, so the server cannot be administered. Add a home-network address with that port to the server's addresses (urls or Kestrel:Endpoints), or change Stratos:Admin:HttpPort.")]
    private static partial void LogPortNotListened(ILogger logger, int port);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Stratos runs in a container. If the administration port {Port} is published through a forwarder that hides the client's address (Docker's userland proxy, ssh -R, socat), every caller looks like the home network. Keep client addresses (host networking, or a reverse proxy listed in Stratos:Network:TrustedProxies); see docs/admin/admin-access.md.")]
    private static partial void LogForwarderWarning(ILogger logger, int port);
}
