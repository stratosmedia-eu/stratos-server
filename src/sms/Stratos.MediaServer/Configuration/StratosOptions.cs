// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>The <c>Stratos</c> configuration section: where the server keeps its files and which port it listens on.</summary>
/// <remarks>
/// Read through <c>IOptions&lt;StratosOptions&gt;</c> the three directories are always absolute paths:
/// <see cref="StratosOptionsSetup"/> fills in the ones the configuration leaves empty.
/// </remarks>
public sealed class StratosOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos";

    /// <summary>
    /// The default HTTP port. Not Jellyfin's 8096 (nor its 8920), so both servers can run on one machine.
    /// </summary>
    public const int DefaultHttpPort = 8790;

    /// <summary>The name a server has when the machine name cannot be used and its owner has not picked one.</summary>
    public const string DefaultServerName = "Stratos";

    /// <summary>
    /// Gets or sets the data directory: identity key, SQLite database, settings, metadata. Empty means
    /// "resolve it" (see <see cref="DataDirResolver"/>).
    /// </summary>
    public string DataDir { get; set; } = string.Empty;

    /// <summary>Gets or sets the cache directory (transcodes, resized images). Empty means <c>{DataDir}/cache</c>.</summary>
    public string CacheDir { get; set; } = string.Empty;

    /// <summary>Gets or sets the log directory. Empty means <c>{DataDir}/logs</c>.</summary>
    public string LogDir { get; set; } = string.Empty;

    /// <summary>The default of <see cref="LogRetainDays"/> (D-40).</summary>
    public const int DefaultLogRetainDays = 30;

    /// <summary>The default of <see cref="LogMaxFileMegabytes"/> (D-40).</summary>
    public const int DefaultLogMaxFileMegabytes = 2;

    /// <summary>Gets or sets how many days a log file is kept, 1 to 365. Default 30. Needs a restart.</summary>
    public int LogRetainDays { get; set; } = DefaultLogRetainDays;

    /// <summary>
    /// Gets or sets the largest size of one log file in megabytes, 1 to 100. Default 2. A day's log rolls over to a new
    /// file when it is reached. Needs a restart.
    /// </summary>
    public int LogMaxFileMegabytes { get; set; } = DefaultLogMaxFileMegabytes;

    /// <summary>
    /// Gets or sets the folder with the published Stratos Server Manager for the browser, served at <c>/admin</c>
    /// (SSM-01.2). Empty means the <c>admin</c> folder next to the server's own files.
    /// </summary>
    public string AdminAppDir { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the folder with the browser build of the TV web client, served at <c>/web</c> while <c>Web:Enabled</c>
    /// is on (TVW-08, D-44). Empty means the <c>web</c> folder next to the server's own files.
    /// </summary>
    public string WebAppDir { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the HTTP port the server listens on, on every network interface. Ignored when
    /// <c>urls</c> or <c>Kestrel:Endpoints</c> is configured.
    /// </summary>
    public int HttpPort { get; set; } = DefaultHttpPort;

    /// <summary>
    /// Gets or sets the name clients show for this server (<c>Stratos:ServerName</c>). Empty (the default) means the machine's host name,
    /// cleaned and shortened (see <see cref="ServerNaming"/>), or <see cref="DefaultServerName"/> when that is not usable.
    /// </summary>
    public string ServerName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address of the source code of this build (<c>Stratos:SourceUrl</c>, HOST-08), shown as <c>sourceUrl</c>
    /// in <c>/api/v1/system/info</c>. Empty means the official repository at this build's version. Anyone who runs a modified
    /// build sets it to where that build's source is offered (AGPL-3.0 section 13).
    /// </summary>
    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address phones reach this server at (<c>Stratos:PublicUrl</c>, AUTH-08), for example
    /// <c>https://media.example.org</c> behind a reverse proxy. The setup QR code of a new server points there; empty
    /// means the server's home-network addresses. An <c>http</c> or <c>https</c> address with an optional path, but
    /// without user name, query, or fragment.
    /// </summary>
    public string PublicUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether new passwords are checked for their length only (<c>Stratos:RelaxedPasswordsForTesting</c>,
    /// default <c>false</c>). For a test server where people try the apps with short passwords; the server warns at
    /// every start while it is on. See <see cref="Core.Auth.PasswordPolicy.RelaxedForTesting"/>.
    /// </summary>
    public bool RelaxedPasswordsForTesting { get; set; }

    /// <summary>
    /// Gets or sets the accounts a test server creates at start when they are missing (<c>Stratos:TestAccounts</c>,
    /// empty by default). Only together with <see cref="RelaxedPasswordsForTesting"/>; the server warns at every start
    /// while any is set. See <see cref="TestAccountOptions"/>.
    /// </summary>
    public IList<TestAccountOptions> TestAccounts { get; } = [];
}
