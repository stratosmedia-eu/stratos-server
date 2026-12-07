// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database;

namespace Stratos.MediaServer.Configuration;

/// <summary>The text printed for <c>--help</c>: every configuration key of the server and how to set it.</summary>
internal static class HelpText
{
    /// <summary>Tells whether the command line asks for the help text.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns><c>true</c> when one of the arguments is <c>--help</c>, <c>-h</c>, or <c>-?</c>.</returns>
    public static bool IsRequested(IEnumerable<string> args) =>
        args.Any(arg => arg is "--help" or "-h" or "-?");

    /// <summary>Writes the help text.</summary>
    /// <param name="writer">Where to write it.</param>
    public static void Write(TextWriter writer)
    {
        writer.WriteLine(
            $"""
            Stratos Media Server (SMS)

            Usage: Stratos.MediaServer [--Key=value ...]
                   Stratos.MediaServer <command> [--Key=value ...]   (identity show, urls, scan, plugins list,
                                                                      admin reset-password, diag export; run a command without arguments for its usage)

            Configuration keys:
              {StratosOptions.SectionName}:{nameof(StratosOptions.DataDir)}             Data directory (identity key, database, settings).
                                          Default: /config in a container, otherwise the user's
                                          application-data folder. Created on first start.
                                          The environment variable {DataDirResolver.EnvironmentVariable} overrides it.
              {StratosOptions.SectionName}:{nameof(StratosOptions.LogRetainDays)}       Days the daily log files are kept (1-365). Default: {StratosOptions.DefaultLogRetainDays} (D-40).
              {StratosOptions.SectionName}:{nameof(StratosOptions.LogMaxFileMegabytes)} Size at which a log file rolls over, in MB (1-100). Default: {StratosOptions.DefaultLogMaxFileMegabytes}.
              {StratosOptions.SectionName}:{nameof(StratosOptions.CacheDir)}            Cache directory. Default: <DataDir>/cache
              Stratos:Intro:KeepFailedAudio         Keep failed fingerprint WAV files in the cache for seven days. Default: false
              {StratosOptions.SectionName}:{nameof(StratosOptions.LogDir)}              Log directory. Default: <DataDir>/logs
              {StratosOptions.SectionName}:{nameof(StratosOptions.AdminAppDir)}         Published Server Manager for the browser, served at /admin.
                                          Default: the admin folder next to the server's files
              {StratosOptions.SectionName}:{nameof(StratosOptions.WebAppDir)}           Browser build of the TV web client, served at /web.
                                          Default: the web folder next to the server's files
              {WebOptions.SectionName}:{nameof(WebOptions.Enabled)}                 false turns the built-in web client (/web) off. Default: true
              {StratosOptions.SectionName}:{nameof(StratosOptions.HttpPort)}            HTTP port, all interfaces. Default: {StratosOptions.DefaultHttpPort}
                                          Ignored when "urls" or "Kestrel:Endpoints" is set.
              {StratosOptions.SectionName}:{nameof(StratosOptions.ServerName)}          Name clients show for this server. Default: the machine name ({StratosOptions.DefaultServerName} if unusable)
              {StratosOptions.SectionName}:{nameof(StratosOptions.SourceUrl)}           Address of this build's source code (AGPL). Default: the official repository; set it for a changed build.
              {StratosOptions.SectionName}:{nameof(StratosOptions.PublicUrl)}           Address phones reach the server at (for example behind a reverse proxy);
                                          the setup QR code of a new server points there. Default: the home-network addresses
              {StratosOptions.SectionName}:{nameof(StratosOptions.RelaxedPasswordsForTesting)}
                                          true checks new passwords for their length only (4 or more).
                                          For a test server, never one reachable from the internet. Default: false
              {StratosOptions.SectionName}:{nameof(StratosOptions.TestAccounts)}:<n>:Email, :Password, :ProfileName, :ServerAdmin
                                          Accounts a test server creates at start when they are missing.
                                          Only with RelaxedPasswordsForTesting. Default: none
              {DatabaseOptions.SectionName}:{nameof(DatabaseOptions.Provider)}           Database provider: sqlite or postgres. Default: {DatabaseOptions.DefaultProvider}
              {DatabaseOptions.SectionName}:{nameof(DatabaseOptions.ConnectionString)}   Connection string of that provider. Not needed for sqlite:
                                          the database is then <DataDir>/database/stratos.db.
                                          With a password it is a secret: set it as an
                                          environment variable, not in a file.
              Plugins:<id>:Enabled        false switches a plugin off (for example Plugins:video:Enabled).
                                          Default: true. GET /api/v1/plugins lists the identifiers.
              Plugins:<MediaType>:Provider  Identifier of the plugin that handles a media type (Video,
                                          Music, Audiobook, Podcast, Ebook, Comic) when a second plugin
                                          can replace the built-in one.
                                          Plugin settings take effect at the next start of the server.
              {AppsOptions.SectionName}:{nameof(AppsOptions.Enabled)}                true turns on the Apps section (/api/v1/apps). Default: false
              {MdnsOptions.SectionName}:{nameof(MdnsOptions.Enabled)}                false stops the mDNS announcement (_stratos._tcp) on the LAN. Default: true
              {OrbitOptions.SectionName}:{nameof(OrbitOptions.Enabled)}               true turns on the store (/api/v1/store). Default: false

            Every key can be set, later sources winning:
              appsettings.json            "Stratos": {"{"} "HttpPort": 9000 {"}"}
              environment variable        Stratos__HttpPort=9000   (two underscores for ':')
              command line                --Stratos:HttpPort=9000
            """);
    }
}
