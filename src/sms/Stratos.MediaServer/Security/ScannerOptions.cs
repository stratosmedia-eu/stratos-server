// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Security;

/// <summary>The <c>Stratos:Security:Scanners</c> section: traps for automated scanners and the temporary blocks they lead to (SEC-08).</summary>
internal sealed class ScannerOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos:Security:Scanners";

    /// <summary>The default probe paths: files and tools that scanners look for and that Stratos never serves.</summary>
    public static readonly string[] DefaultProbePaths =
    [
        "/wp-login.php", "/wp-admin", "/wp-content", "/wp-includes", "/xmlrpc.php", "/.env", "/.git", "/.svn", "/.aws", "/.ssh",
        "/phpmyadmin", "/pma", "/vendor/phpunit", "/cgi-bin", "/config.php", "/server-status", "/actuator", "/boaform", "/solr", "/.DS_Store",
    ];

    /// <summary>Gets or sets a value indicating whether the traps and temporary blocks are on. An admin can change it at run time (it is then stored as a server setting).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets the paths that mark a caller as a scanner. A path matches itself and everything below it. Empty turns the traps off.</summary>
    public string[] ProbePaths { get; set; } = DefaultProbePaths;

    /// <summary>Gets or sets how many seconds a trapped request is held before it gets its 404. 0 answers at once.</summary>
    public int TarpitSeconds { get; set; } = 3;

    /// <summary>Gets or sets how many trapped requests are held at the same time; further ones are answered at once.</summary>
    public int MaxTarpitted { get; set; } = 32;

    /// <summary>Gets or sets how many days a caller that hit a trap is blocked. 0 turns the blocks off (the traps still hold the request).</summary>
    public int BlockDays { get; set; } = 3;

    /// <summary>Gets or sets how many minutes a caller that ran into the sign-in rate limit is blocked. 0 turns this off.</summary>
    public int SignInBlockMinutes { get; set; } = 60;
}
