// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Options;

namespace Stratos.MediaServer.Security;

/// <summary>
/// Holds requests for known probe paths for a few seconds, flags their caller, and answers a blocked caller like an unknown
/// path (SEC-08.2, SEC-08.3). A trapped or blocked request gets the same plain 404 as any path that does not exist.
/// </summary>
internal sealed partial class ScannerTrapMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ScannerBlockList _blocks;
    private readonly ScannerOptions _options;
    private readonly ScannerSettings _settings;
    private readonly string[] _paths;
    private readonly int _maxHeld;
    private int _held;

    /// <summary>Initializes a new instance of the <see cref="ScannerTrapMiddleware"/> class.</summary>
    /// <param name="next">The next middleware.</param>
    /// <param name="blocks">The block list.</param>
    /// <param name="options">The scanner options.</param>
    /// <param name="settings">The scanner switch as it is now.</param>
    /// <param name="endpoints">The mapped routes: a probe path that covers one of them is dropped.</param>
    /// <param name="logger">The logger.</param>
    public ScannerTrapMiddleware(RequestDelegate next, ScannerBlockList blocks, IOptions<ScannerOptions> options, ScannerSettings settings, EndpointDataSource endpoints, ILogger<ScannerTrapMiddleware> logger)
    {
        _next = next;
        _blocks = blocks;
        _options = options.Value;
        _settings = settings;
        var routes = LiteralPrefixes(endpoints);
        var wanted = _options.ProbePaths.Select(each => "/" + each.Trim().Trim('/')).ToArray();
        _paths = [.. wanted.Where(probe => !routes.Any(route => Covers(probe, route)))];
        foreach (var dropped in wanted.Except(_paths))
        {
            LogProbeCoversRoute(logger, dropped);
        }

        _maxHeld = Math.Max(_options.MaxTarpitted, 1);
    }

    /// <summary>Runs the middleware.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the request is answered or handed on.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        // Most requests are neither a probe nor from a blocked caller: they never wait for the stored settings.
        if (_blocks.IsEmpty && !IsProbe(context.Request.Path))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        await _settings.EnsureLoadedAsync(context.RequestAborted).ConfigureAwait(false);
        if (!_settings.Enabled)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        if (_blocks.IsBlocked(context))
        {
            await PlainNotFound.WriteAsync(context).ConfigureAwait(false);
            return;
        }

        if (!IsProbe(context.Request.Path) || !_blocks.CanBlock(context))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        _blocks.Flag(context, "trap");
        if (_options.TarpitSeconds > 0 && Interlocked.Increment(ref _held) <= _maxHeld)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_options.TarpitSeconds), context.RequestAborted).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The scanner gave up; nothing to answer.
                return;
            }
            finally
            {
                Interlocked.Decrement(ref _held);
            }
        }
        else if (_options.TarpitSeconds > 0)
        {
            Interlocked.Decrement(ref _held);
        }

        await PlainNotFound.WriteAsync(context).ConfigureAwait(false);
    }

    private bool IsProbe(PathString path)
    {
        var value = path.Value ?? string.Empty;
        foreach (var probe in _paths)
        {
            if (value.StartsWith(probe, StringComparison.OrdinalIgnoreCase)
                && (value.Length == probe.Length || value[probe.Length] == '/' || probe.EndsWith(".php", StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The literal start of every mapped route, for example <c>/api/v1/libraries</c> (a route that starts with a parameter has none).</summary>
    /// <param name="endpoints">The mapped routes.</param>
    /// <returns>The prefixes, lower case.</returns>
    internal static IReadOnlyList<string> LiteralPrefixes(EndpointDataSource endpoints) =>
        [.. endpoints.Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => "/" + string.Join('/', endpoint.RoutePattern.PathSegments
                .TakeWhile(segment => segment.Parts.All(part => part is RoutePatternLiteralPart))
                .Select(segment => string.Concat(segment.Parts.OfType<RoutePatternLiteralPart>().Select(part => part.Content))))
                .ToLowerInvariant())
            .Where(prefix => prefix.Length > 1)
            .Distinct()];

    private static bool Covers(string probe, string route) =>
        route.StartsWith(probe, StringComparison.OrdinalIgnoreCase) && (route.Length == probe.Length || route[probe.Length] == '/');

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning,
        Message = "The scanner trap {Path} would also catch a route of this server and is not used. Remove it from Stratos:Security:Scanners:ProbePaths.")]
    private static partial void LogProbeCoversRoute(ILogger logger, string path);
}
