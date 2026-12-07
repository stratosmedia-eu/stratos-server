// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Store;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Security;
using Stratos.Sdk;
using Stratos.Sdk.Store;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/store</c>: Orbit's two tabs and the third-party stores (ORB-03, D-05). The Official tab and the
/// Third-party stores tab are separate routes with separate shapes; no route lists both. Only when
/// <see cref="Configuration.OrbitOptions.Enabled"/>. For server admins.
/// </summary>
internal static class StoreEndpoints
{
    private const string StoresPath = "/api/v1/store/third-party/stores";

    /// <summary>Maps the store endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapStoreEndpoints(this RouteGroupBuilder api)
    {
        var store = api.MapGroup("/store").WithTags("Orbit").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        store.MapGet("/official/packages", ListOfficialAsync)
            .Produces<OfficialPackagesDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary("List the Official tab")
            .WithDescription("The signed Stratos catalog only. Filters: type (plugin or app), mediaType, category, installed, hasUpdate. Empty while no official key is pinned.");
        store.MapGet("/third-party/packages", ListThirdPartyAsync)
            .Produces<ThirdPartyPackagesDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary("List the Third-party stores tab")
            .WithDescription("The packages of the added third-party stores, each with its store, always unverified and out-of-process. Filters as in the Official tab, plus storeId.");
        store.MapGet("/third-party/stores", ListStoresAsync)
            .Produces<IReadOnlyList<ThirdPartyStoreDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary("List the third-party stores")
            .WithDescription("Empty on a new server: no third-party store is ever preconfigured.");
        store.MapPost("/third-party/stores", AddStoreAsync)
            .Produces<ThirdPartyStoreDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Add a third-party store by URL")
            .WithDescription("Body: url (https, of its catalog.json), acceptUnverified (true once the admin accepted \"unofficial, not reviewed by Stratos\"), name. The catalog must be signed; its keys are trusted from then on.");
        store.MapDelete("/third-party/stores/{id:guid}", RemoveStoreAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Remove a third-party store")
            .WithDescription("409 store.inUse while something installed from it is still installed.");
        return api;
    }

    private static async Task<IResult> ListOfficialAsync(
        StoreBrowser browser, string? type, MediaType? mediaType, string? category, bool? installed, bool? hasUpdate, CancellationToken cancellationToken) =>
        Filter(type, mediaType, category, installed, hasUpdate) is { } filter
            ? Results.Ok(await browser.ListOfficialAsync(filter, cancellationToken))
            : Results.ValidationProblem(new Dictionary<string, string[]> { ["type"] = ["type is plugin or app."] });

    private static async Task<IResult> ListThirdPartyAsync(
        StoreBrowser browser, Guid? storeId, string? type, MediaType? mediaType, string? category, bool? installed, bool? hasUpdate, CancellationToken cancellationToken) =>
        Filter(type, mediaType, category, installed, hasUpdate) is { } filter
            ? Results.Ok(await browser.ListThirdPartyAsync(storeId, filter, cancellationToken))
            : Results.ValidationProblem(new Dictionary<string, string[]> { ["type"] = ["type is plugin or app."] });

    private static async Task<IResult> ListStoresAsync(IPackageStoreRepository stores, CancellationToken cancellationToken) =>
        Results.Ok<IReadOnlyList<ThirdPartyStoreDto>>([.. (await stores.ListThirdPartyAsync(cancellationToken)).Select(ToDto)]);

    private static async Task<IResult> AddStoreAsync(AddThirdPartyStoreRequest request, AddThirdPartyStoreHandler handler, CancellationToken cancellationToken)
    {
        var added = await handler.HandleAsync(request, cancellationToken);
        return added.IsFailure ? ProblemResult.From(added.Error) : Results.Created($"{StoresPath}/{added.Value.Id}", ToDto(added.Value));
    }

    private static async Task<IResult> RemoveStoreAsync(Guid id, IPackageStoreRepository stores, CancellationToken cancellationToken)
    {
        var removed = await stores.RemoveThirdPartyAsync(id, cancellationToken);
        return removed.IsFailure ? ProblemResult.From(removed.Error) : Results.NoContent();
    }

    private static PackageFilter? Filter(string? type, MediaType? mediaType, string? category, bool? installed, bool? hasUpdate)
    {
        PackageKind? kind = type switch
        {
            null => null,
            "plugin" => PackageKind.Plugin,
            "app" => PackageKind.App,
            _ => (PackageKind)(-1),
        };
        return kind == (PackageKind)(-1) ? null : new PackageFilter(kind, mediaType, category, installed, hasUpdate);
    }

    private static ThirdPartyStoreDto ToDto(ThirdPartyStore store) =>
        new(store.Id, store.Name, store.Url.AbsoluteUri, store.AddedAt, [.. store.Keys.Select(key => key.KeyId)]);
}
