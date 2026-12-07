// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Routing.Patterns;
using Stratos.Core.Results;
using Stratos.Core.Server;

namespace Stratos.MediaServer.AdminListener;

/// <summary>
/// The path the web admin is served at once the setup is finished (SEC-08.4): chosen by the admin, kept as the server
/// setting <see cref="Key"/>. While the setup is open the well-known <c>/admin</c> serves the wizard.
/// </summary>
/// <param name="store">The server settings.</param>
/// <param name="clock">The clock.</param>
/// <param name="services">Gives the mapped routes, read once, whose first segments a path may not take.</param>
internal sealed class AdminPath(IServerSettingStore store, TimeProvider clock, IServiceProvider services)
{
    /// <summary>The server setting that holds the path.</summary>
    public const string Key = "admin.path";

    /// <summary>The names that are always refused: what scanners and people try first, and routes the server uses itself.</summary>
    public static readonly IReadOnlySet<string> BuiltInRefused = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "administrator", "manage", "manager", "dashboard", "setup", "login", "panel", "control", "console", "wp-admin", "cpanel",
        "system", "settings", "backend", "webadmin", "sysadmin", "stratos", "health", "status", "swagger", "openapi", "hubs", "static",
        "socket", "websocket", "assets", "media", "images", "scripts",
    };

    private IReadOnlySet<string>? _routeSegments;

    private string? _cached;
    private bool _loaded;

    /// <summary>Checks a path against the rules.</summary>
    /// <param name="path">The path the admin chose, without slashes.</param>
    /// <param name="extraRefused">The configured names to refuse as well.</param>
    /// <returns>The path as stored (lower case), or <see cref="AdminPathErrors.Invalid"/> or <see cref="AdminPathErrors.TooCommon"/>.</returns>
    /// <param name="routeSegments">First path segments of mapped routes (compared in lower case), which a path may not take.</param>
    public static Result<string> Validate(string? path, IEnumerable<string> extraRefused, IReadOnlySet<string>? routeSegments = null)
    {
        ArgumentNullException.ThrowIfNull(extraRefused);

        var value = path?.Trim().ToLowerInvariant();
        if (value is null || value.Length is < 6 or > 64 || value[0] == '-' || value[^1] == '-'
            || !value.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
        {
            return AdminPathErrors.Invalid;
        }

        return BuiltInRefused.Contains(value) || routeSegments?.Contains(value) == true || extraRefused.Any(each => string.Equals(each.Trim().Trim('/'), value, StringComparison.OrdinalIgnoreCase))
            ? AdminPathErrors.TooCommon
            : value;
    }

    /// <summary>Checks a path against the rules and against the first path segment of every route this server maps (Jellyfin-compatible ones included).</summary>
    /// <param name="path">The path the admin chose, without slashes.</param>
    /// <param name="extraRefused">The configured names to refuse as well.</param>
    /// <returns>The path as stored, or an error as <see cref="Validate"/> describes.</returns>
    public Result<string> Check(string? path, IEnumerable<string> extraRefused) =>
        Validate(path, extraRefused, _routeSegments ??= RouteSegments());

    /// <summary>Gets the chosen path.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The path, or <see langword="null"/> when none was chosen yet (a server set up before this setting existed).</returns>
    public async ValueTask<string?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded)
        {
            return _cached;
        }

        var setting = await store.GetAsync(Key, cancellationToken).ConfigureAwait(false);
        _cached = setting?.JsonValue is { Length: > 1 } json && json[0] == '"' ? json[1..^1] : null;
        _loaded = true;
        return _cached;
    }

    /// <summary>Stores the path. Call it with a path that <see cref="Validate"/> accepted.</summary>
    /// <param name="path">The validated path.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the path is stored.</returns>
    public async Task SetAsync(string path, CancellationToken cancellationToken = default)
    {
        await store.SetAsync(new ServerSetting(Key, $"\"{path}\""), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        _cached = path;
        _loaded = true;
    }

    private HashSet<string> RouteSegments() =>
        new(services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.PathSegments is [{ Parts: [RoutePatternLiteralPart] }, ..])
            .Select(endpoint => ((RoutePatternLiteralPart)endpoint.RoutePattern.PathSegments[0].Parts[0]).Content.ToLowerInvariant()), StringComparer.Ordinal);
}
