// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Audit;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/system/metadata-providers/tmdb</c> (VID-02.1, D-25): the admin app's setting for the TMDb key,
/// for server admins on the home network. The key is checked with one call to TMDb, stored encrypted, and never returned.
/// </summary>
internal static class MetadataProviderEndpoints
{
    private const string Tmdb = "tmdb";

    /// <summary>Maps the endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapMetadataProviderEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/system/metadata-providers/tmdb").WithTags("System").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        group.MapGet("/", GetAsync)
            .WithSummary("Get the TMDb key settings")
            .WithDescription("Whether TMDb is on, whether a key is set, and where it comes from (settings or configuration). The key is never returned.")
            .Produces<MetadataProviderKeyDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapPut("/", SetAsync)
            .WithSummary("Set the TMDb key")
            .WithDescription("Checks the key with one call to TMDb, then stores it encrypted. A stored key wins over the one in the configuration. Use the API Read Access Token.")
            .Produces<MetadataProviderKeyDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapDelete("/", DeleteAsync)
            .WithSummary("Remove the stored TMDb key")
            .WithDescription("Deletes the key entered in the admin app. A key in the configuration, if any, is used again.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static MetadataProviderKeyDto Describe(IProviderKeyStore store, IProviderKeySettings provider)
    {
        var source = store.Contains(Tmdb) ? "settings" : provider.HasConfiguredKey ? "configuration" : null;
        return new MetadataProviderKeyDto(source is not null, source is not null, source);
    }

    private static IProviderKeySettings? Find(IEnumerable<IProviderKeySettings> providers) =>
        providers.FirstOrDefault(each => each.ProviderId == Tmdb);

    private static IResult GetAsync(IProviderKeyStore store, IEnumerable<IProviderKeySettings> providers) =>
        Find(providers) is { } provider ? Results.Ok(Describe(store, provider)) : NotAvailable();

    private static async Task<IResult> SetAsync(
        SetMetadataProviderKeyRequest request,
        ClaimsPrincipal user,
        IProviderKeyStore store,
        IEnumerable<IProviderKeySettings> providers,
        IAuditWriter audit,
        CancellationToken cancellationToken)
    {
        if (Find(providers) is not { } provider)
        {
            return NotAvailable();
        }

        var apiKey = request.ApiKey?.Trim();
        if (string.IsNullOrEmpty(apiKey) || apiKey.Length > 2048 || apiKey.Any(char.IsControl))
        {
            return ProblemResult.From(Error.Validation("tmdb.keyInvalid", "The TMDb key is required, up to 2048 characters, without control characters."));
        }

        var checkedKey = await provider.CheckKeyAsync(apiKey, cancellationToken);
        if (checkedKey.IsFailure)
        {
            return ProblemResult.From(checkedKey.Error);
        }

        await store.SaveAsync(Tmdb, apiKey, cancellationToken);
        await WriteAuditAsync(audit, user, "set", cancellationToken);
        return Results.Ok(Describe(store, provider));
    }

    private static async Task<IResult> DeleteAsync(
        ClaimsPrincipal user,
        IProviderKeyStore store,
        IAuditWriter audit,
        CancellationToken cancellationToken)
    {
        if (await store.DeleteAsync(Tmdb, cancellationToken))
        {
            await WriteAuditAsync(audit, user, "removed", cancellationToken);
        }

        return Results.NoContent();
    }

    private static ProblemResult NotAvailable() =>
        ProblemResult.From(Error.NotFound("tmdb.notAvailable", "The video plugin is not on, so there is no TMDb setting."));

    // The audit entry names the setting and what happened, never the key.
    private static Task<bool> WriteAuditAsync(IAuditWriter audit, ClaimsPrincipal user, string action, CancellationToken cancellationToken) =>
        audit.WriteAsync(
            AuditTrail.Basic,
            AuditEventTypes.SettingChanged,
            AuditResult.Success,
            AuditActorKind.User,
            new AuditWriteOptions
            {
                ActorId = Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId) ? accountId : null,
                SubjectType = "setting",
                DetailsJson = $$"""{"key":"tmdb.apiKey","value":"{{action}}"}""",
            },
            cancellationToken);
}
