// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Storage;
using Stratos.Core.Streaming;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Status;
using Stratos.MediaServer.Streaming;
using Stratos.Sdk.Errors;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps direct play (STR-01): <c>GET</c> and <c>HEAD /api/v1/items/{id}/stream</c>, the original file with HTTP range
/// requests.
/// </summary>
/// <remarks>
/// <para>
/// A player authenticates with a stream token in the query (<c>?token=</c>, STR-01.2), because AVPlay and ExoPlayer cannot
/// always send a header; a client that can send one may use its access token instead (<c>Authorization: Bearer</c>, with a
/// chosen profile). The token is never logged: ASP.NET's request lines, which quote the URL, are held at Warning
/// (<see cref="Logging.LoggingExtensions"/>), and Stratos' own log lines name the item only.
/// </para>
/// <para>
/// The visibility filter is applied for the token's profile on every request (D-13): an item the profile may no longer
/// see answers 404, like a missing one. A token that is malformed, expired, for another item, or of an ended sign-in
/// answers 401.
/// </para>
/// </remarks>
internal static class StreamEndpoints
{
    /// <summary>The query parameter that carries the stream token.</summary>
    public const string TokenParameter = "token";

    /// <summary>Maps the stream endpoint below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapStreamEndpoints(this RouteGroupBuilder api)
    {
        // Anonymous at the routing level: the handler accepts either a stream token or an access token, and checks both itself.
        api.MapMethods("/items/{id:guid}/stream", [HttpMethods.Get, HttpMethods.Head], StreamAsync)
            .AllowAnonymous()
            .WithTags("Items")
            .WithSummary("Stream the original file (direct play)")
            .WithDescription(
                "The file as it is, with HTTP range requests (206 and Content-Range). Authenticated by a stream token in the query (token=…, "
                + "from playback-info) or by an access token with a chosen profile. An item the profile may not see is a 404; a stream token "
                + "that is expired, for another item, or of an ended sign-in is a 401; a root that cannot be reached is a 503.")
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        return api;
    }

    private static async Task<IResult> StreamAsync(
        Guid id,
        HttpContext context,
        IStreamTokens tokens,
        IDirectPlayFiles files,
        ILoggerFactory loggers,
        BandwidthMeter meter,
        CancellationToken cancellationToken)
    {
        var (profileId, failure) = await ResolveProfileAsync(context, id, tokens, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var opened = await files.OpenAsync(id, profileId!.Value, cancellationToken);
        if (opened.IsFailure)
        {
            return StorageErrors.IsOffline(opened.Error)
                ? ProblemResult.From(opened.Error) with { Status = StatusCodes.Status503ServiceUnavailable, Type = ProblemTypes.Unavailable, Title = "Unavailable" }
                : ProblemResult.From(opened.Error);
        }

        return new DirectPlayResult(opened.Value, id, loggers.CreateLogger(typeof(DirectPlayResult).FullName!), meter);
    }

    /// <summary>
    /// Finds who is asking for a file of an item: the stream token in the query, else the access token of a signed-in
    /// profile (also used by the subtitle endpoint, SUB-03).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="itemId">The item the request is for; a stream token must be for it.</param>
    /// <param name="tokens">Validates stream tokens.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The profile, or the response to send instead.</returns>
    internal static async Task<(Guid? ProfileId, IResult? Failure)> ResolveProfileAsync(HttpContext context, Guid itemId, IStreamTokens tokens, CancellationToken cancellationToken)
    {
        var query = context.Request.Query[TokenParameter];
        if (query.Count > 0)
        {
            if (query.Count != 1 || string.IsNullOrEmpty(query[0]))
            {
                return (null, ProblemResult.From(AuthErrors.InvalidToken));
            }

            var grant = await tokens.ValidateAsync(query[0]!, itemId, cancellationToken);
            return grant.IsFailure ? (null, ProblemResult.From(grant.Error)) : (grant.Value.ProfileId, null);
        }

        if (context.User.Identity?.IsAuthenticated == true)
        {
            return Guid.TryParse(context.User.FindFirstValue(StratosClaims.Profile), out var profileId)
                ? (profileId, null)
                : (null, ProblemResult.From(AuthErrors.Forbidden));
        }

        return (null, ProblemResult.From(AuthErrors.NotAuthenticated));
    }
}
