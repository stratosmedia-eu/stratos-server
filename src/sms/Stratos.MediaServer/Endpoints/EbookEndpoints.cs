// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Stratos.Core.Auth;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Plugin.Ebooks.Data;
using Stratos.Plugin.Ebooks.Model;
using Stratos.Plugin.Ebooks.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Ebooks;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps the Ebooks reading progress and Continue reading routes.</summary>
internal static class EbookEndpoints
{
    private const int MaxCfiLength = 4096;


    /// <summary>Maps Ebooks routes below the API version group.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapEbookEndpoints(this RouteGroupBuilder api)
    {
        var items = api.MapGroup("/items/{id:guid}").WithTags("Ebooks").RequireAuthorization(AuthPolicies.Viewer);
        items.MapGet("/ebook-progress", GetProgressAsync)
            .WithSummary("Get the profile's reading position for an ebook")
            .Produces<EbookReadingProgressDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapPut("/ebook-progress", PutProgressAsync)
            .WithSummary("Save the profile's reading position for an ebook")
            .Produces<EbookReadingProgressDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapGet("/accounts/me/ebooks/continue", ContinueReadingAsync)
            .WithTags("Ebooks")
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List visible books the profile is still reading")
            .Produces<IReadOnlyList<EbookContinueReadingItem>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        return api;
    }

    private static async Task<IResult> GetProgressAsync(Guid id, ClaimsPrincipal user, IItemBrowseQueries browse,
        IEbookStore ebooks, CancellationToken cancellationToken)
    {
        if (!TryProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await VisibleBookAsync(id, profileId, browse, ebooks, cancellationToken).ConfigureAwait(false) is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var progress = await ebooks.GetReadingProgressAsync(profileId, id, cancellationToken).ConfigureAwait(false);
        return progress is null ? ProblemResult.From(MediaItemErrors.NotFound(id)) : Results.Ok(ToDto(progress));
    }

    private static async Task<IResult> PutProgressAsync(Guid id, [FromBody] SaveEbookProgressRequest request, ClaimsPrincipal user,
        IItemBrowseQueries browse, IEbookStore ebooks, TimeProvider time, CancellationToken cancellationToken)
    {
        if (!TryProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var book = await VisibleBookAsync(id, profileId, browse, ebooks, cancellationToken).ConfigureAwait(false);
        if (book is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        if (Validate(request, book.Format) is { } validation)
        {
            return ProblemResult.Validation(validation);
        }

        var progress = new EbookReadingProgress(profileId, id, request.Cfi, request.Percentage, time.GetUtcNow());
        await ebooks.SaveReadingProgressAsync(progress, cancellationToken).ConfigureAwait(false);
        return Results.Ok(ToDto(progress));
    }

    private static async Task<IResult> ContinueReadingAsync(ClaimsPrincipal user, IEbookReadingQueries queries,
        CancellationToken cancellationToken, int limit = 20)
    {
        if (!TryProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (limit is < 1 or > 100)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["limit"] = ["limit is 1 to 100."] });
        }

        return Results.Ok(await queries.ListContinueReadingAsync(profileId, limit, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<EbookDetails?> VisibleBookAsync(Guid id, Guid profileId, IItemBrowseQueries browse,
        IEbookStore ebooks, CancellationToken cancellationToken)
    {
        if (await browse.GetAsync(id, profileId, cancellationToken).ConfigureAwait(false) is not { } item || item.Kind != ItemKind.Book)
        {
            return null;
        }

        return await ebooks.GetBookAsync(id, cancellationToken).ConfigureAwait(false);
    }

    private static Dictionary<string, string[]>? Validate(SaveEbookProgressRequest request, BookFormat format)
    {
        var errors = new Dictionary<string, string[]>();
        if (format == BookFormat.Epub)
        {
            if (!IsCfi(request.Cfi))
            {
                errors["cfi"] = [$"CFI must be a valid EPUB CFI no longer than {MaxCfiLength} characters."];
            }
        }
        else if (request.Cfi is not null)
        {
            errors["cfi"] = ["PDF progress uses percentage and cannot include cfi."];
        }

        // Both formats keep a percentage; it is what Continue reading filters on (100 is finished).
        if (request.Percentage is not { } percentage || percentage is < 0 or > 100 || decimal.Round(percentage, 2) != percentage)
        {
            errors["percentage"] = ["Progress is a percentage from 0 to 100 with no more than two decimal places."];
        }

        return errors.Count == 0 ? null : errors;
    }

    private static bool IsCfi(string? value)
    {
        if (value is not { Length: > 9 and <= MaxCfiLength } || !value.StartsWith("epubcfi(", StringComparison.Ordinal) || value[^1] != ')'
            || value.Any(char.IsControl) || value.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var depth = 0;
        for (var index = 8; index < value.Length - 1; index++)
        {
            if (value[index] == '^')
            {
                index++;
                if (index >= value.Length - 1)
                {
                    return false;
                }
            }
            else if (value[index] == '(')
            {
                depth++;
            }
            else if (value[index] == ')' && --depth < 0)
            {
                return false;
            }
        }

        return depth == 0 && value.AsSpan(8, value.Length - 9).Contains('/');
    }

    private static bool TryProfile(ClaimsPrincipal user, out Guid profileId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);

    private static EbookReadingProgressDto ToDto(EbookReadingProgress progress) =>
        new(progress.UpdatedAt, progress.Percentage, progress.Cfi);
}
