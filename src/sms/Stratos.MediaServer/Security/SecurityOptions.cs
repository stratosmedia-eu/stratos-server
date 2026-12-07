// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Security;

/// <summary>The <c>Stratos:Security</c> section: CORS, HTTPS, and the rate limit of the sign-in endpoints.</summary>
internal sealed class SecurityOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos:Security";

    /// <summary>The default number of requests per minute and client address that the <c>auth</c> policy allows.</summary>
    public const int DefaultAuthPermitPerMinute = 20;

    /// <summary>
    /// Gets or sets the origins that browsers may call the API from, for example <c>https://tv.example.org</c>.
    /// Empty (the default) means no cross-origin access: the admin web app is served by the server itself and is
    /// same-origin. A wildcard is not accepted.
    /// </summary>
    public string[] CorsAllowedOrigins { get; set; } = [];

    /// <summary>
    /// Gets or sets whether plain-HTTP requests are redirected to HTTPS. Default <c>false</c>, so plain HTTP keeps
    /// working on the LAN. It has an effect only when an HTTPS address is configured, and never on a plugin's own port.
    /// </summary>
    public bool RedirectToHttps { get; set; }

    /// <summary>The default of <see cref="RemoteAuthPermitPerMinute"/>.</summary>
    public const int DefaultRemoteAuthPermitPerMinute = 10;

    /// <summary>
    /// Gets or sets how many requests per minute one client address on the home network may make to endpoints with the
    /// <c>auth</c> policy.
    /// </summary>
    public int AuthPermitPerMinute { get; set; } = DefaultAuthPermitPerMinute;

    /// <summary>
    /// Gets or sets how many requests per minute one client address outside the home network (or an unknown one) may make
    /// to endpoints with the <c>auth</c> policy (NET1-04). A value above <see cref="AuthPermitPerMinute"/> counts as that value:
    /// a remote caller never gets more than a local one.
    /// </summary>
    public int RemoteAuthPermitPerMinute { get; set; } = DefaultRemoteAuthPermitPerMinute;

    /// <summary>The default of <see cref="DevicePollPermitPerMinute"/>: ten TVs polling every five seconds.</summary>
    public const int DefaultDevicePollPermitPerMinute = 120;

    /// <summary>
    /// Gets or sets how many device sign-in polls per minute one client address may make (<c>device-poll</c> policy,
    /// AUTH-07), on the home network or outside it.
    /// </summary>
    public int DevicePollPermitPerMinute { get; set; } = DefaultDevicePollPermitPerMinute;

    /// <summary>
    /// Gets or sets whether the first-run setup may be done from outside the home network (NET1-04). Default
    /// <c>false</c>: a remote caller gets 403 while the server waits for its setup. Only for a server that has no home
    /// network, such as one in a data centre; an SSH tunnel to the server's own machine is the safer way.
    /// </summary>
    public bool AllowRemoteSetup { get; set; }
}
