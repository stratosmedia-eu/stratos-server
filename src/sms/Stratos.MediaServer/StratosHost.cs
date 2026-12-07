// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Auth;
using Stratos.Core;
using Stratos.Core.Database;
using Stratos.Core.Database.Migrations;
using Stratos.Core.Setup;
using Stratos.Database.Postgres;
using Stratos.Database.Sqlite;
using Stratos.MediaServer.AdminApp;
using Stratos.MediaServer.WebApp;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Endpoints;
using Stratos.MediaServer.Health;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Logging;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.OpenApi;
using Stratos.MediaServer.Plugins;
using Stratos.MediaServer.Realtime;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.ServerInfo;
using Stratos.MediaServer.RelayTunnel;
using Stratos.MediaServer.Setup;
using Stratos.Plugin.Abstractions;
using Stratos.Storage;

namespace Stratos.MediaServer;

/// <summary>Builds the Stratos Media Server host. <c>Program</c> and the tests both go through here.</summary>
internal static class StratosHost
{
    private const string KestrelEndpointsSection = "Kestrel:Endpoints";

    /// <summary>Creates the builder with every layer's services and the built-in plugins registered.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The builder; tests add or replace services on it before <see cref="Build"/>.</returns>
    /// <exception cref="PluginConfigurationException">Thrown when the <c>Plugins</c> section cannot be applied.</exception>
    public static WebApplicationBuilder CreateBuilder(string[] args) => CreateBuilder(args, BuiltInPlugins.Create());

    /// <summary>Creates the builder with every layer's services and the given plugins registered.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="plugins">The plugins of this server. Tests pass their own.</param>
    /// <returns>The builder; tests add or replace services on it before <see cref="Build"/>.</returns>
    /// <exception cref="PluginConfigurationException">Thrown when the <c>Plugins</c> section cannot be applied.</exception>
    public static WebApplicationBuilder CreateBuilder(string[] args, IReadOnlyList<IStratosPlugin> plugins)
    {
        var builder = WebApplication.CreateBuilder(args);

        // In every environment, not only Development: a missing registration or a scoped service resolved
        // from the root stops the start-up instead of failing on the first request that needs it.
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });

        builder.AddStratosLogging();
        builder.Services
            .AddStratosCore()
            .AddStratosDatabase(builder.Configuration, SqliteDatabase.Provider, PostgresDatabase.Provider)
            .AddStratosStorage()
            .AddStratosHost(builder.Configuration)
            .AddStratosPlugins(builder.Configuration, plugins);

        // No "Server: Kestrel" header (SEC-08.1).
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

        UseConfiguredPort(builder);
        return builder;
    }

    private static readonly Action<ILogger, int, Exception?> _relaxedPasswordsWarning = LoggerMessage.Define<int>(
        LogLevel.Warning,
        new EventId(1, "RelaxedPasswords"),
        "Stratos:RelaxedPasswordsForTesting is on: new passwords are checked for their length only ({MinLength} characters or more). Use this on a test server only.");

    private static readonly Action<ILogger, string, Exception?> _modifiedBuildWarning = LoggerMessage.Define<string>(
        LogLevel.Warning,
        new EventId(2, "ModifiedBuildSourceOffer"),
        "This build has local changes, but its source offer still points at the official repository ({SourceUrl}). Anyone who uses this server over the network is entitled to the source of what runs here (AGPL-3.0 section 13): set Stratos:SourceUrl to where you publish it.");

    /// <summary>Builds the host, creates its directories, and maps the endpoints.</summary>
    /// <param name="builder">A builder from <see cref="CreateBuilder(string[])"/>.</param>
    /// <returns>The host, ready to run.</returns>
    /// <exception cref="OptionsValidationException">Thrown when the <c>Stratos</c> section is invalid.</exception>
    /// <exception cref="ServerIdentityException">Thrown when the stored identity of the server cannot be read.</exception>
    public static WebApplication Build(WebApplicationBuilder builder)
    {
        var app = builder.Build();

        var options = app.Services.GetRequiredService<IOptions<StratosOptions>>().Value;
        Directory.CreateDirectory(options.DataDir);
        Directory.CreateDirectory(options.CacheDir);
        Directory.CreateDirectory(options.LogDir);

        if (options.RelaxedPasswordsForTesting)
        {
            _relaxedPasswordsWarning(app.Logger, PasswordPolicy.RelaxedMinLength, null);
        }

        if (app.Services.GetRequiredService<SourceOffer>() is { IsModifiedOfficial: true, Url: { } sourceUrl })
        {
            _modifiedBuildWarning(app.Logger, sourceUrl, null);
        }

        // Now, not on the first request: an identity that cannot be read must stop the start-up.
        app.Services.GetRequiredService<IServerIdentity>();

        app.UseStratosResponseHeaders();
        app.UseStratosErrorHandling();
        app.UseStratosRelayTunnel();
        app.UseMiddleware<RetiredApiVersionMiddleware>();
        app.UseStratosTrustedProxies();
        app.UseMiddleware<ScannerTrapMiddleware>();
        app.UseStratosAdminListener();
        app.UseSetupGate();
        app.UseStratosSecurity();
        app.UseStratosAdminApp();
        app.UseStratosWebApp();
        app.UseAuthentication();
        app.UseStratosRemoteAdminCheck();
        app.UseAuthorization();
        app.MapStratosApi();
        app.MapStatusPage();
        app.MapSetupLandingPage();
        app.MapStratosHealth();
        app.MapStratosRealtime();
        app.MapStratosOpenApi();
        BuiltInPlugins.MapEndpoints(app);
        OwnPortCheck.Register(app);
        return app;
    }

    /// <summary>
    /// Applies the pending database migrations and records that for <c>/health/ready</c>. Call it after
    /// <see cref="Build"/> and before the host starts listening.
    /// </summary>
    /// <param name="app">The built host.</param>
    /// <param name="cancellationToken">Token to cancel the migrations.</param>
    /// <returns>A task that completes when the schema is current.</returns>
    /// <exception cref="MigrationFailedException">Thrown when a script fails; the server must not run on a half-migrated schema.</exception>
    public static async Task MigrateAsync(WebApplication app, CancellationToken cancellationToken = default)
    {
        await app.Services.MigrateStratosDatabaseAsync(cancellationToken).ConfigureAwait(false);
        app.Services.GetRequiredService<MigrationState>().MarkCompleted();
    }

    /// <summary>
    /// Writes the one-time setup code to the log while the server has no account, with the QR code of the setup link
    /// under it (AUTH-08), and removes a code that is left over once it has one (DECISIONS.md D-16).
    /// </summary>
    /// <param name="app">The built and migrated host.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the code is announced or removed.</returns>
    public static async Task AnnounceSetupAsync(WebApplication app, CancellationToken cancellationToken = default)
    {
        var code = app.Services.GetRequiredService<SetupCode>();
        if (await app.Services.GetRequiredService<ISetupStore>().IsCompletedAsync(cancellationToken).ConfigureAwait(false))
        {
            code.Retire();
        }
        else
        {
            code.Announce();
            app.Services.GetRequiredService<SetupLinkAnnouncer>().Announce(code.Code);
        }
    }

    /// <summary>Builds, migrates, and runs the host until it is stopped.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="error">Where the one-line message goes when the configuration or the migrations stop the start-up.</param>
    /// <returns>0 after a normal stop, 1 when the server could not start.</returns>
    public static async Task<int> RunAsync(string[] args, TextWriter error)
    {
        try
        {
            await using var app = Build(CreateBuilder(args));
            await MigrateAsync(app).ConfigureAwait(false);
            await TestAccountSeeder.SeedAsync(app).ConfigureAwait(false);
            await AnnounceSetupAsync(app).ConfigureAwait(false);
            await app.RunAsync().ConfigureAwait(false);
            return 0;
        }
        catch (Exception exception) when (exception is OptionsValidationException or MigrationFailedException or PluginConfigurationException or ServerIdentityException)
        {
            // A configuration mistake is for the person starting the server: one line, not a stack trace.
            await error.WriteLineAsync($"Stratos could not start: {exception.Message}").ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>
    /// Listens on <c>Stratos:HttpPort</c> and on the ports of the enabled plugins on every interface, and on
    /// <c>Stratos:Admin:HttpPort</c> on home-network addresses only, unless the addresses are configured the
    /// ASP.NET Core way (<c>urls</c>, <c>Kestrel:Endpoints</c>).
    /// </summary>
    /// <remarks>
    /// <c>ASPNETCORE_HTTP_PORTS</c> does not count: the .NET container images set it to 8080, and the
    /// documented Stratos port must hold in a container too.
    /// </remarks>
    private static void UseConfiguredPort(WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        if (!string.IsNullOrWhiteSpace(configuration[WebHostDefaults.ServerUrlsKey])
            || configuration.GetSection(KestrelEndpointsSection).GetChildren().Any())
        {
            return;
        }

        var port = configuration.GetValue<int?>($"{StratosOptions.SectionName}:{nameof(StratosOptions.HttpPort)}")
            ?? StratosOptions.DefaultHttpPort;
        // Enabled built-in plugins with a port of their own (the Jellyfin-compatible API) get it here.
        var catalog = (PluginCatalog)builder.Services.Single(service => service.ServiceType == typeof(PluginCatalog)).ImplementationInstance!;
        var ownPorts = BuiltInPlugins.GetOwnPorts(catalog, configuration);
        if (ownPorts.Contains(port))
        {
            // On a shared port the plugin's routes would be the only ones that answer, and the native API would be gone.
            throw new PluginConfigurationException(
                $"Port {port} is set both as {StratosOptions.SectionName}:{nameof(StratosOptions.HttpPort)} and as the port of a plugin (Plugins:jellyfin_compat:HttpPort). They must differ.");
        }

        // The administration listens on home-network addresses only, never on every interface (D-37).
        var admin = configuration.GetSection(AdminListenerOptions.SectionName).Get<AdminListenerOptions>() ?? new AdminListenerOptions();
        if (admin.HttpPort == port || ownPorts.Contains(admin.HttpPort))
        {
            throw new PluginConfigurationException(
                $"Port {admin.HttpPort} is set as {AdminListenerOptions.SectionName}:{nameof(AdminListenerOptions.HttpPort)} and as the media port or a plugin's port. They must differ.");
        }

        var adminUrls = admin.BindAddresses.All(each => AdminListenerAddresses.TryParseBindAddress(each, admin.TrustCgnatVpn, out _))
            ? AdminListenerAddresses.GetUrls(admin.HttpPort, admin.BindAddresses, AdminListenerAddresses.GetInterfaceAddresses(), admin.TrustCgnatVpn)
            : [];

        // An invalid address leaves the administration unbound here; the options validator then stops the start-up with its name.
        int[] ports = [port, .. ownPorts];
        builder.WebHost.UseUrls([.. ports.Select(each => $"http://*:{each}"), .. adminUrls]);
    }
}
