// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.MediaInputs;

/// <summary>
/// The one request the loopback media listener answers (NSRC-04): <c>GET /media/{lease}/{name}?token=…</c>, the bytes of
/// the leased file, with HTTP range requests (206, <c>Content-Range</c>, <c>Accept-Ranges: bytes</c>) mapped onto the
/// storage provider's seekable stream.
/// </summary>
/// <remarks>
/// <para>
/// The listener is bound to <c>127.0.0.1</c> only; this handler checks it once more, on every request: both ends of
/// the connection must be loopback addresses and the <c>Host</c> must name one (no DNS rebinding through a browser on
/// the same machine). Anything else is a 403.
/// </para>
/// <para>
/// There is no routing, no directory listing, and no other path: the path must be exactly the one the lease was
/// issued for, or the answer is a 404, the same as for an unknown lease, a wrong token, or an expired one. The URL is
/// never logged (the token is in its query); log lines name the lease ID only.
/// </para>
/// </remarks>
internal static partial class LoopbackMediaEndpoint
{
    /// <summary>The first segment of every URL.</summary>
    internal const string PathPrefix = "/media/";

    /// <summary>The query parameter that carries the token.</summary>
    internal const string TokenParameter = "token";

    /// <summary>Builds the URL of a lease.</summary>
    /// <param name="baseAddress">The listener's address, <c>http://127.0.0.1:{port}/</c>.</param>
    /// <param name="lease">The lease.</param>
    /// <returns>The URL, with the file's name as the last segment so FFmpeg can see its extension.</returns>
    public static Uri UrlFor(Uri baseAddress, LoopbackMediaLeases.Lease lease) =>
        new(baseAddress, $"{PathPrefix.TrimStart('/')}{lease.Id}/{Uri.EscapeDataString(StoragePath.GetName(lease.Path))}?{TokenParameter}={lease.Token}");

    /// <summary>Answers one request.</summary>
    /// <param name="context">The request.</param>
    /// <param name="leases">The open leases.</param>
    /// <param name="providers">The storage providers, by kind.</param>
    /// <param name="logger">The log.</param>
    /// <param name="cancellationToken">The listener's stop token; with the request's own token it ends the read of the file.</param>
    /// <returns>A task that completes when the response is written.</returns>
    public static async Task HandleAsync(
        HttpContext context,
        LoopbackMediaLeases leases,
        IReadOnlyDictionary<StorageKind, IStorageProvider> providers,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var connection = context.Connection;
        if (!IsLoopback(connection.LocalIpAddress) || !IsLoopback(connection.RemoteIpAddress) || !IsLoopbackHost(context.Request.Host))
        {
            LogRefused(logger, connection.LocalIpAddress);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!HttpMethods.IsGet(context.Request.Method))
        {
            context.Response.Headers.Allow = HttpMethods.Get;
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }

        if (FindLease(context.Request, leases) is not { } lease)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // A job that ends (the lease is disposed) takes its open responses with it.
        using var revoked = lease.Ended.Register(context.Abort);
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, cancellationToken);
        try
        {
            var opened = await providers[lease.Root.Kind].OpenReadAsync(lease.Root, lease.Path, reading.Token);
            if (opened.IsFailure)
            {
                LogOpenFailed(logger, lease.Id, opened.Error.Code);
                context.Response.StatusCode = StorageErrors.IsOffline(opened.Error)
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status404NotFound;
                return;
            }

            await using var stream = opened.Value;
            await Results.Stream(stream, "application/octet-stream", enableRangeProcessing: true).ExecuteAsync(context);
        }
        catch (OperationCanceledException) when (reading.IsCancellationRequested)
        {
            // FFmpeg closes a connection whenever it seeks, and a revoked lease aborts it; nothing went wrong.
        }
        catch (IOException exception)
        {
            // The root went away while the file was being read (D-11: an infrastructure failure, not a result).
            LogReadFailed(logger, lease.Id, exception);
            context.Abort();
        }
    }

    private static LoopbackMediaLeases.Lease? FindLease(HttpRequest request, LoopbackMediaLeases leases)
    {
        var path = request.Path.Value;
        if (path is null || !path.StartsWith(PathPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var slash = path.IndexOf('/', PathPrefix.Length);
        if (slash < 0)
        {
            return null;
        }

        var tokens = request.Query[TokenParameter];
        var lease = leases.Find(path[PathPrefix.Length..slash], tokens.Count == 1 ? tokens[0] : null);

        // Only the exact path the lease was issued for: '/media/{id}/{name}', nothing below or beside it.
        return lease is not null && string.Equals(path[(slash + 1)..], StoragePath.GetName(lease.Path), StringComparison.Ordinal)
            ? lease
            : null;
    }

    private static bool IsLoopback(IPAddress? address) =>
        address is not null && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private static bool IsLoopbackHost(HostString host) =>
        host.HasValue && IPAddress.TryParse(host.Host.Trim('[', ']'), out var address) && IsLoopback(address);

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Refused a request to the loopback media listener from a caller that is not this machine, to {Local}: only this machine may read it, by IP address.")]
    private static partial void LogRefused(ILogger logger, IPAddress? local);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The file of media input lease {LeaseId} cannot be opened: {ErrorCode}.")]
    private static partial void LogOpenFailed(ILogger logger, string leaseId, string errorCode);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Reading the file of media input lease {LeaseId} failed; the connection was closed.")]
    private static partial void LogReadFailed(ILogger logger, string leaseId, Exception exception);
}
