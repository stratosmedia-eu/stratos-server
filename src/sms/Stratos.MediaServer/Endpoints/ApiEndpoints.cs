// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps the native REST API (<c>/api/v1</c>, api-conventions.md).</summary>
/// <remarks>
/// <para>
/// <b>The pattern every feature follows.</b> One file per feature, <c>Endpoints/&lt;Feature&gt;Endpoints.cs</c>,
/// with one extension method that maps the feature's group below the version group, and one line here that
/// calls it. An endpoint only translates HTTP to one command or query handler from <c>Stratos.Core</c>,
/// which is injected as a parameter (no mediator, code-style.md "Design Principles"), and translates the
/// <c>Result</c> back.
/// </para>
/// <example>
/// <code>
/// internal static class LibraryEndpoints
/// {
///     public static RouteGroupBuilder MapLibraryEndpoints(this RouteGroupBuilder api)
///     {
///         var libraries = api.MapGroup("/libraries");
///         libraries.MapGet("/{id:guid}", GetAsync);
///         return api;
///     }
///
///     private static async Task&lt;IResult&gt; GetAsync(Guid id, GetLibraryHandler handler, CancellationToken cancellationToken) =&gt;
///         (await handler.HandleAsync(id, cancellationToken)).ToHttpResult();   // HOST-02.1
/// }
/// </code>
/// </example>
/// </remarks>
internal static class ApiEndpoints
{
    /// <summary>The path prefix of version 1 of the native API.</summary>
    public const string V1Prefix = "/api/v1";

    /// <summary>Maps every feature of the native API.</summary>
    /// <param name="app">The route builder of the host.</param>
    /// <returns>The <c>/api/v1</c> group, for conventions that apply to the whole API.</returns>
    public static RouteGroupBuilder MapStratosApi(this IEndpointRouteBuilder app)
    {
        var v1 = app.MapGroup(V1Prefix);

        v1.MapSystemEndpoints();
        v1.MapSetupEndpoints();
        v1.MapAuthEndpoints();
        v1.MapMyAccountEndpoints();
        v1.MapShellMenuEndpoints();
        v1.MapAvatarEndpoints();
        v1.MapRatingGroupEndpoints();
        v1.MapAccountEndpoints();
        v1.MapInviteEndpoints();
        v1.MapCollectionEndpoints();
        v1.MapJobEndpoints();
        v1.MapStatusEndpoints();
        v1.MapOutsideServiceEndpoints();
        v1.MapRemoteAdminEndpoints();
        v1.MapScannerBlockEndpoints();
        v1.MapRatingCountrySettingEndpoints();
        v1.MapProfileLimitSettingEndpoints();
        v1.MapRatingEndpoints();
        v1.MapAdminPathEndpoints();
        v1.MapMetadataProviderEndpoints();
        v1.MapPluginEndpoints();
        v1.MapLibraryEndpoints();
        v1.MapStoragePlacesEndpoints();
        v1.MapPersonEndpoints();
        v1.MapWatchlistEndpoints();
        v1.MapContinueEndpoints();
        v1.MapImageEndpoints();
        v1.MapTrickplayEndpoints();
        v1.MapPeopleEndpoints();
        v1.MapItemEndpoints();
        v1.MapHomeVideoEndpoints();
        v1.MapPlaybackEndpoints();
        v1.MapProgressEndpoints();
        v1.MapHomeEndpoints();
        v1.MapHlsEndpoints();
        v1.MapStreamEndpoints();
        v1.MapSubtitleEndpoints();
        if (app.ServiceProvider.GetRequiredService<AppsOptions>().Enabled)
        {
            v1.MapAppEndpoints();
        }

        if (app.ServiceProvider.GetRequiredService<OrbitOptions>().Enabled)
        {
            v1.MapStoreEndpoints();
        }

        // One line per feature.
        return v1;
    }
}
