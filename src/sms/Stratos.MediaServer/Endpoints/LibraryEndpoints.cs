// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Stratos.Core.Access;
using Stratos.Core.Collections;
using Stratos.Core.Collections.Commands;
using Stratos.Core.Auth;
using Stratos.Core.Items.Queries;
using Stratos.Core.Libraries;
using Stratos.Core.Jobs.Backfill;
using Stratos.Core.Libraries.Commands;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Scanning;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Libraries;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Scanning;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/libraries</c> (LIB-01): server admins manage libraries; every signed-in profile browses the libraries
/// the visibility filter lets it see (DECISIONS.md D-13).
/// </summary>
internal static class LibraryEndpoints
{
    /// <summary>Maps the library endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapLibraryEndpoints(this RouteGroupBuilder api)
    {
        var libraries = api.MapGroup("/libraries").WithTags("Libraries");

        libraries.MapGet("/", ListAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<IReadOnlyList<LibraryDto>>(StatusCodes.Status200OK)
            .WithSummary("List libraries")
            .WithDescription("A server admin gets every library with its roots. Any other profile gets only the libraries it may see, without roots.");
        libraries.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<LibraryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a library")
            .WithDescription("Roots are sent to server admins only. A library the profile may not see is a 404, like a missing one.");
        libraries.MapGet("/{id:guid}/items", ListItemsAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<PagedResult<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List the items of a library")
            .WithDescription("The top-level items, ordered by sort title. Paged (page, pageSize up to 100). A library the profile may not see is a 404. When the library shows collections instead of their titles (collapse in its collection settings), a server collection with a title of the library the profile may see is listed once, as an entry of kind collection whose id opens GET /api/v1/collections/{id}, and its titles are not listed; a title in several collections shows each of them, a title in none shows itself.");

        libraries.MapGet("/{id:guid}/letters", ListLettersAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<IReadOnlyList<LibraryLetterDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List the A–Z index of a library")
            .WithDescription("Counts visible top-level items by the first letter of their folded sort title. # is first, followed by occupied A–Z buckets. Query: type (comma-separated item kinds, default all). Use nameStartsWith on GET /api/v1/items with this library as parentId to list a bucket.");

        libraries.MapPost("/", CreateAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces<LibraryDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithSummary("Create a library")
            .WithDescription("422 when no enabled plugin handles the media type. The media type cannot be changed later. Video libraries require content: films never resolve episodes, series never resolve films, and homeVideos libraries are private to ownerAccountId (default: the creating admin's account) until that account shares it. Other media types do not use video content.");
        libraries.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces<LibraryDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Rename a library and replace its roots")
            .WithDescription("content, when given, changes what a video library holds; items already in it keep what they were resolved as. A library cannot become or stop being homeVideos (409 library.contentLocked). Removing a root deletes its items and their watch history: 409 with itemsToRemove until confirmItemRemoval is true, and 409 while the root is offline.");
        libraries.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Delete a library")
            .WithDescription("Deletes the library with its roots, items, and their watch history. Files on disk are never touched.");
        libraries.MapPost("/{id:guid}/scan", StartScanAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces<ScanStatusDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Scan a library")
            .WithDescription("Answers 202 and scans in the background; progress arrives as LibraryScanProgress over SignalR. 409 scan.alreadyRunning while a scan of the library runs. The body is optional: mode is incremental or full, acceptMissing confirms a root the mass-missing guard held back.");
        libraries.MapPost("/{id:guid}/analyse", AnalyseAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces<AnalyseLibraryResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Analyse a library")
            .WithDescription("Queues the analysis its items are missing, at low priority, in batches (GAPS #58): kinds is any of trickplay, fingerprints, loudness (the body is optional; all that this server can run when empty). Items that already have the result are skipped. Answers 202 with the kinds that will run; progress is in GET /api/v1/system/jobs. 400 analysis.kindUnknown, 409 analysis.unavailable (for example fpcalc is not installed), 404 library.notFound.");
        libraries.MapGet("/{id:guid}/shares", GetSharesAsync)
            .RequireAuthorization(AuthPolicies.AccountAdmin)
            .Produces<LibrarySharesDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get who a home-video library is shared with")
            .WithDescription("For an admin of the owning account only; 404 library.notFound for every other library, so the answer reveals nothing about them.");
        libraries.MapPut("/{id:guid}/shares", SetSharesAsync)
            .RequireAuthorization(AuthPolicies.AccountAdmin)
            .Produces<LibrarySharesDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Share a home-video library with chosen accounts")
            .WithDescription("Body: accountIds, the accounts besides the owner whose profiles may see it; empty makes it private again. Nothing else ever shares it: not household access, not invites.");
        libraries.MapGet("/{id:guid}/collection-settings", GetCollectionSettingsAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces<LibraryCollectionSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get the collection switches of a library")
            .WithDescription("automatic (create collections automatically), minTitles (an automatic collection needs at least this many titles of the library) and collapse (list a collection instead of its titles).");
        libraries.MapPut("/{id:guid}/collection-settings", SetCollectionSettingsAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces<LibraryCollectionSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Set the collection switches of a library")
            .WithDescription("minTitles is 1 to 100 (400 collection.minTitlesInvalid otherwise). Automatic collections that exist stay when the switch is turned off.");
        libraries.MapGet("/{id:guid}/scan", GetScanStatusAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces<ScanStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get the scan status of a library")
            .WithDescription("Whether a scan runs now, and the outcome of the last one since the server started.");
        libraries.MapGet("/{id:guid}/cover", (Guid id, ClaimsPrincipal user, ILibraryQueries queries, IContentAccessPolicy policy, LibraryArtwork artwork, CancellationToken cancellationToken) =>
                ArtworkAsync(id, LibraryArtworkKind.Card, user, queries, policy, artwork, cancellationToken))
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<byte[]>(StatusCodes.Status200OK, "image/webp")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get the card picture of a library")
            .WithDescription("The uploaded picture, or the default of the library's media type. A library the profile may not see is a 404.");
        libraries.MapGet("/{id:guid}/icon", (Guid id, ClaimsPrincipal user, ILibraryQueries queries, IContentAccessPolicy policy, LibraryArtwork artwork, CancellationToken cancellationToken) =>
                ArtworkAsync(id, LibraryArtworkKind.Icon, user, queries, policy, artwork, cancellationToken))
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces<byte[]>(StatusCodes.Status200OK, "image/webp")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get the small icon of a library")
            .WithDescription("The uploaded picture at icon size, or the default of the library's media type.");
        libraries.MapPut("/{id:guid}/cover", SetCoverAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Upload the cover of a library")
            .WithDescription("A multipart request with the picture as its file: JPEG, PNG or WebP, at most 5 MB, checked by its first bytes. Stored re-encoded at card and icon size; never served as the original.");
        libraries.MapDelete("/{id:guid}/cover", DeleteCoverAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Remove the cover of a library")
            .WithDescription("The library shows the default of its media type again.");
        return api;
    }

    private static async Task<IResult> ArtworkAsync(
        Guid id,
        LibraryArtworkKind kind,
        ClaimsPrincipal user,
        ILibraryQueries queries,
        IContentAccessPolicy policy,
        LibraryArtwork artwork,
        CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await queries.GetByIdAsync(id, cancellationToken) is not { } library
            || (!IsServerAdmin(user) && !await policy.CanSeeLibraryAsync(profileId, id, cancellationToken)))
        {
            return ProblemResult.From(LibraryErrors.NotFound(id));
        }

        return Results.Bytes(await artwork.ReadAsync(id, library.MediaType, library.Content, kind, cancellationToken), "image/webp");
    }

    private static async Task<IResult> SetCoverAsync(Guid id, HttpRequest request, ILibraryQueries queries, LibraryArtwork artwork, CancellationToken cancellationToken)
    {
        if (await queries.GetByIdAsync(id, cancellationToken) is null)
        {
            return ProblemResult.From(LibraryErrors.NotFound(id));
        }

        // The whole body is refused before it is read: by its declared length, and by the server's own limit for a body without one.
        if (request.ContentLength is { } declared && declared > LibraryArtwork.MaxRequestBytes)
        {
            return TooLargeResult();
        }

        request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>()?.MaxRequestBodySize = LibraryArtwork.MaxRequestBytes;
        var form = await request.ReadFormAsync(cancellationToken);
        if (form.Files.Count == 0)
        {
            return ProblemResult.From(LibraryErrors.CoverMissing);
        }

        var file = form.Files[0];
        if (file.Length > LibraryArtwork.MaxUploadBytes)
        {
            return ProblemResult.From(LibraryErrors.CoverTooLarge);
        }

        var bytes = new byte[file.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(bytes, cancellationToken);
        }

        var saved = await artwork.SaveCustomAsync(id, bytes, cancellationToken);
        return saved.IsFailure ? ProblemResult.From(saved.Error) : Results.NoContent();
    }

    private static IResult TooLargeResult() => Results.Problem(
        title: LibraryErrors.CoverTooLarge.Message,
        statusCode: StatusCodes.Status413PayloadTooLarge,
        extensions: new Dictionary<string, object?> { ["code"] = LibraryErrors.CoverTooLarge.Code });

    private static async Task<IResult> DeleteCoverAsync(Guid id, ILibraryQueries queries, LibraryArtwork artwork, CancellationToken cancellationToken)
    {
        if (await queries.GetByIdAsync(id, cancellationToken) is null)
        {
            return ProblemResult.From(LibraryErrors.NotFound(id));
        }

        artwork.DeleteCustom(id);
        return Results.NoContent();
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, ILibraryQueries queries, CancellationToken cancellationToken)
    {
        if (IsServerAdmin(user))
        {
            return Results.Ok(await queries.ListAsync(cancellationToken));
        }

        return TryReadProfile(user, out var profileId)
            ? Results.Ok(await queries.ListVisibleAsync(profileId, cancellationToken))
            : ProblemResult.From(AuthErrors.InvalidToken);
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal user, ILibraryQueries queries, IContentAccessPolicy policy, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var isAdmin = IsServerAdmin(user);
        if (!isAdmin && !await policy.CanSeeLibraryAsync(profileId, id, cancellationToken))
        {
            return ProblemResult.From(LibraryErrors.NotFound(id));
        }

        return await queries.GetByIdAsync(id, cancellationToken) is { } library
            ? Results.Ok(isAdmin ? library : library with { Roots = null })
            : ProblemResult.From(LibraryErrors.NotFound(id));
    }

    private static async Task<IResult> ListLettersAsync(
        Guid id, ClaimsPrincipal user, IContentAccessPolicy policy, IItemBrowseQueries queries, CancellationToken cancellationToken, string? type = null)
    {
        var errors = new Dictionary<string, string[]>();
        var kinds = ItemEndpoints.ParseKinds(type, [], errors);
        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (!await policy.CanSeeLibraryAsync(profileId, id, cancellationToken))
        {
            return ProblemResult.From(LibraryErrors.NotFound(id));
        }

        var counts = await queries.ListLettersAsync(profileId, id, kinds, cancellationToken);
        return Results.Ok(counts.Select(count => new LibraryLetterDto(count.Letter, count.ItemCount)).ToArray());
    }

    private static async Task<IResult> ListItemsAsync(
        Guid id,
        ClaimsPrincipal user,
        IContentAccessPolicy policy,
        IMediaItemQueries items,
        CancellationToken cancellationToken,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["page"] = [$"page is 1 or more and pageSize 1 to {PageRequest.MaxPageSize}."] });
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return await policy.CanSeeLibraryAsync(profileId, id, cancellationToken)
            ? Results.Ok(await items.ListByLibraryAsync(id, profileId, request, cancellationToken))
            : ProblemResult.From(LibraryErrors.NotFound(id));
    }

    private static async Task<IResult> CreateAsync(CreateLibraryRequest request, ClaimsPrincipal user, CreateLibraryHandler handler, ILibraryQueries queries, CancellationToken cancellationToken)
    {
        var caller = Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId) ? accountId : (Guid?)null;
        var created = await handler.HandleAsync(request, caller, cancellationToken);
        if (created.IsFailure)
        {
            return ProblemResult.From(created.Error);
        }

        return Results.Created($"{ApiEndpoints.V1Prefix}/libraries/{created.Value}", await queries.GetByIdAsync(created.Value, cancellationToken));
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpdateLibraryRequest request, UpdateLibraryHandler handler, ILibraryQueries queries, CancellationToken cancellationToken)
    {
        var updated = await handler.HandleAsync(id, request, cancellationToken);
        return updated.IsFailure ? ProblemResult.From(updated.Error) : Results.Ok(await queries.GetByIdAsync(id, cancellationToken));
    }

    private static async Task<IResult> DeleteAsync(Guid id, DeleteLibraryHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(id, cancellationToken)).ToHttpResult();

    private static async Task<IResult> StartScanAsync(Guid id, StartScanRequest? request, ILibraryQueries queries, LibraryScanCoordinator scans, CancellationToken cancellationToken)
    {
        if (await queries.GetByIdAsync(id, cancellationToken) is null)
        {
            return ProblemResult.From(LibraryErrors.NotFound(id));
        }

        request ??= new StartScanRequest();
        var mode = request.Mode == LibraryScanMode.Full ? ScanMode.Full : ScanMode.Incremental;
        var started = scans.TryStart(new ScanRequest(id, mode, request.AcceptMissing));
        return started.IsFailure
            ? ProblemResult.From(started.Error)
            : Results.Accepted($"{ApiEndpoints.V1Prefix}/libraries/{id}/scan", scans.GetStatus(id));
    }

    private static async Task<IResult> AnalyseAsync(Guid id, AnalyseLibraryRequest? request, ILibraryQueries queries, AnalysisBackfill backfill, CancellationToken cancellationToken)
    {
        if (await queries.GetByIdAsync(id, cancellationToken) is null)
        {
            return ProblemResult.From(LibraryErrors.NotFound(id));
        }

        var started = backfill.Request(id, request?.Kinds ?? []);
        return started.IsFailure
            ? ProblemResult.From(started.Error)
            : Results.Accepted($"{ApiEndpoints.V1Prefix}/system/jobs", new AnalyseLibraryResponse(started.Value));
    }

    private static async Task<IResult> GetScanStatusAsync(Guid id, ILibraryQueries queries, LibraryScanCoordinator scans, CancellationToken cancellationToken) =>
        await queries.GetByIdAsync(id, cancellationToken) is null
            ? ProblemResult.From(LibraryErrors.NotFound(id))
            : Results.Ok(scans.GetStatus(id));

    private static async Task<IResult> GetCollectionSettingsAsync(Guid id, ICollectionAutomationStore store, CancellationToken cancellationToken) =>
        await store.GetSettingsAsync(id, cancellationToken) is { } settings
            ? Results.Ok(new LibraryCollectionSettingsDto(settings.Automatic, settings.MinTitles, settings.Collapse))
            : ProblemResult.From(LibraryErrors.NotFound(id));

    private static async Task<IResult> SetCollectionSettingsAsync(Guid id, LibraryCollectionSettingsDto request, SetLibraryCollectionSettingsHandler handler, CancellationToken cancellationToken)
    {
        var set = await handler.HandleAsync(id, request.Automatic, request.MinTitles, request.Collapse, cancellationToken);
        return set.IsFailure
            ? ProblemResult.From(set.Error)
            : Results.Ok(new LibraryCollectionSettingsDto(set.Value.Automatic, set.Value.MinTitles, set.Value.Collapse));
    }

    private static async Task<IResult> GetSharesAsync(Guid id, ClaimsPrincipal user, ILibraryRepository repository, ILibraryShareStore shares, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var library = await repository.GetByIdAsync(id, cancellationToken);
        return library is null || library.OwnerAccountId != accountId
            ? ProblemResult.From(LibraryErrors.NotFound(id))
            : Results.Ok(new LibrarySharesDto(await shares.GetAccountIdsAsync(id, cancellationToken)));
    }

    private static async Task<IResult> SetSharesAsync(Guid id, LibrarySharesDto request, ClaimsPrincipal user, SetLibrarySharesHandler handler, ILibraryShareStore shares, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var set = await handler.HandleAsync(id, request.AccountIds ?? [], accountId, cancellationToken);
        return set.IsFailure ? ProblemResult.From(set.Error) : Results.Ok(new LibrarySharesDto(await shares.GetAccountIdsAsync(id, cancellationToken)));
    }

    private static bool IsServerAdmin(ClaimsPrincipal user) =>
        user.HasClaim(StratosClaims.Role, "serverAdmin");

    private static bool TryReadProfile(ClaimsPrincipal user, out Guid profileId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);
}

/// <summary>The body of <c>POST /api/v1/libraries/{id}/analyse</c>.</summary>
/// <param name="Kinds">The analyses to run: <c>trickplay</c>, <c>fingerprints</c>, <c>loudness</c>. All that can run when empty or missing.</param>
internal sealed record AnalyseLibraryRequest(string[]? Kinds);

/// <summary>The answer to <c>POST /api/v1/libraries/{id}/analyse</c>.</summary>
/// <param name="Kinds">The analyses that will run.</param>
internal sealed record AnalyseLibraryResponse(IReadOnlyList<string> Kinds);
