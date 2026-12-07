// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using System.Text.Json;
using Stratos.Core.Audit;
using Stratos.Core.Server;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps the server default rating-country setting for server admins.</summary>
internal static class RatingCountrySettingEndpoints
{
    private const string SettingKey = "ratings.country";

    /// <summary>Maps the rating-country setting endpoint below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapRatingCountrySettingEndpoints(this RouteGroupBuilder api)
    {
        var settings = api.MapGroup("/system/settings/rating-country")
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin)
            .OnAdminListener();

        settings.MapGet("/", async (IServerSettingStore store, CancellationToken cancellationToken) =>
            {
                var setting = await store.GetAsync(SettingKey, cancellationToken);
                var country = setting is null ? null : JsonSerializer.Deserialize<string>(setting.JsonValue);
                return Results.Ok(new RatingCountrySettingDto(country));
            })
            .WithSummary("Read the default content-rating country")
            .Produces<RatingCountrySettingDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        settings.MapPut("/", async (RatingCountrySettingDto request, IServerSettingStore store, ClaimsPrincipal user, IAuditWriter audit, TimeProvider clock, CancellationToken cancellationToken) =>
            {
                var country = NormalizeCountry(request.Country);
                if (request.Country is not null && country is null)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["country"] = ["A rating country is a two-letter ISO 3166-1 code."] });
                }

                await store.SetAsync(new ServerSetting(SettingKey, JsonSerializer.Serialize(country)), clock.GetUtcNow(), cancellationToken);
                await audit.WriteAsync(
                    AuditTrail.Basic,
                    AuditEventTypes.SettingChanged,
                    AuditResult.Success,
                    AuditActorKind.User,
                    new AuditWriteOptions
                    {
                        ActorId = Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId) ? accountId : null,
                        SubjectType = "setting",
                        DetailsJson = JsonSerializer.Serialize(new { key = SettingKey, country }),
                    },
                    cancellationToken);
                return Results.Ok(new RatingCountrySettingDto(country));
            })
            .WithSummary("Change the default content-rating country")
            .Produces<RatingCountrySettingDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static string? NormalizeCountry(string? value)
    {
        var country = value?.Trim();
        return country is { Length: 2 } && char.IsAsciiLetter(country[0]) && char.IsAsciiLetter(country[1])
            ? country.ToUpperInvariant()
            : null;
    }
}
