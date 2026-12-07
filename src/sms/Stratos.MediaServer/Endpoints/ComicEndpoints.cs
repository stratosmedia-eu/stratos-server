// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Stratos.Core.Auth;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Plugin.Comics.Data;
using Stratos.Plugin.Comics.Model;
using Stratos.Plugin.Comics.Queries;
using Stratos.Plugin.Comics.Reading;
using Stratos.Sdk;
using Stratos.Sdk.Comics;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps the Comics page, manifest, and per-profile page-progress routes.</summary>
internal static class ComicEndpoints
{
    /// <summary>The fixed widths a page is rendered at (see <c>ComicPageCache.WidthBuckets</c>).</summary>
    private static readonly int[] WidthBuckets = ComicPageCache.WidthBuckets;

    /// <summary>The most bytes of rendered comic pages kept in the image cache before the oldest are deleted.</summary>
    private const long MaxCacheBytes = ComicPageCache.MaxCacheBytes;

    /// <summary>Maps Comics routes below the API version group.</summary>
    public static RouteGroupBuilder MapComicEndpoints(this RouteGroupBuilder api)
    {
        var items = api.MapGroup("/items/{id:guid}").WithTags("Comics").RequireAuthorization(AuthPolicies.Viewer);
        items.MapGet("/pages", ManifestAsync)
            .WithSummary("List a comic issue's pages")
            .Produces<ComicPageManifestDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapGet("/pages/{page:int}", PageAsync)
            .WithSummary("Get a comic page as WebP")
            .WithDescription($"Page numbers start at 1. Optional width is clamped to {ImageRequest.MaxSide}; without it, the page's original size is used.")
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "image/webp")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapGet("/comic-progress", GetProgressAsync)
            .WithSummary("Get the profile's reading progress for a comic issue")
            .Produces<ComicReadingProgressDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapPut("/comic-progress", PutProgressAsync)
            .WithSummary("Save the profile's reading progress for a comic issue")
            .Produces<ComicReadingProgressDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/accounts/me/comics/continue", ContinueReadingAsync)
            .WithTags("Comics")
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List comic issues the profile is still reading")
            .Produces<IReadOnlyList<ComicContinueReadingItem>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        return api;
    }

    private static async Task<IResult> ManifestAsync(
        Guid id, ClaimsPrincipal user, IItemBrowseQueries browse, IMediaItemRepository items, IComicStore comics,
        CancellationToken cancellationToken)
    {
        var visible = await VisibleIssueAsync(id, user, browse, items, comics, cancellationToken).ConfigureAwait(false);
        if (visible is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        return Results.Ok(new ComicPageManifestDto(id, visible.Value.Issue.Pages.Count,
            [.. visible.Value.Issue.Pages.Select((page, index) => new ComicPageDto(index + 1, page.SizeBytes, page.IsDoublePage, PageTypeName(page.Type), page.Width, page.Height))]));
    }

    private static async Task<IResult> PageAsync(
        Guid id, int page, int? width, HttpContext context, ClaimsPrincipal user, IItemBrowseQueries browse,
        IMediaItemRepository items, ILibraryRepository libraries, IComicStore comics, IEnumerable<IStorageProvider> providers, IStorageRootResolver rootResolver,
        IImageProcessor processor, IOptions<StratosOptions> options, TimeProvider time, CancellationToken cancellationToken)
    {
        if (page < 1 || width is < 1)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]>
            {
                [page < 1 ? "page" : "width"] = ["Page numbers and a supplied width must be at least 1."],
            });
        }

        var visible = await VisibleIssueAsync(id, user, browse, items, comics, cancellationToken).ConfigureAwait(false);
        if (visible is null || page > visible.Value.Issue.Pages.Count)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var item = visible.Value.Item;
        if (item.RootId is not { } rootId || item.Path is not { } path)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var library = await libraries.GetByIdAsync(item.LibraryId, cancellationToken).ConfigureAwait(false);
        var root = library?.Roots.FirstOrDefault(each => each.Id == rootId);
        var provider = root is null ? null : providers.FirstOrDefault(each => each.Kind == root.Kind);
        if (root is null || provider is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var stat = await provider.StatAsync(await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), path, cancellationToken).ConfigureAwait(false);
        if (stat.IsFailure || stat.Value.IsDirectory)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var normalizedWidth = BucketWidth(width);
        var sourceModified = stat.Value.ModifiedAt.ToUniversalTime();
        var cacheKeyInput = FormattableString.Invariant($"{id:N}|{page}|{normalizedWidth?.ToString(CultureInfo.InvariantCulture) ?? "original"}|{sourceModified.UtcTicks}");
        var cacheKey = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cacheKeyInput)));
        var cacheRoot = Path.Combine(options.Value.CacheDir, "images", "resized");
        var cachePath = Path.Combine(cacheRoot, id.ToString("N", CultureInfo.InvariantCulture), "comic-" + cacheKey + ".webp");
        if (File.Exists(cachePath))
        {
            File.SetLastWriteTimeUtc(cachePath, time.GetUtcNow().UtcDateTime);
            return CachedPageResult(context, cachePath, cacheKey, sourceModified);
        }

        var archive = await provider.OpenReadAsync(await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), path, cancellationToken).ConfigureAwait(false);
        if (archive.IsFailure)
        {
            return ProblemResult.From(archive.Error);
        }

        Result<byte[]> pageBytes;
        await using (archive.Value.ConfigureAwait(false))
        {
            pageBytes = ComicArchive.ReadPage(archive.Value, visible.Value.Issue.Pages[page - 1].EntryName);
        }

        if (pageBytes.IsFailure)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var analysis = processor.Analyze(pageBytes.Value);
        if (analysis.IsFailure)
        {
            return ProblemResult.From(analysis.Error);
        }

        var rendered = processor.Render(pageBytes.Value, new ImageRequest { MaxWidth = normalizedWidth }, ImageFormat.WebP);
        if (rendered.IsFailure)
        {
            return ProblemResult.From(rendered.Error);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
        var temporary = cachePath + "." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".tmp";
        await File.WriteAllBytesAsync(temporary, rendered.Value, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, cachePath, overwrite: true);
        ComicPageCache.Trim(cacheRoot, MaxCacheBytes);
        return CachedPageResult(context, cachePath, cacheKey, sourceModified);
    }

    /// <summary>
    /// Rounds a requested width up to the next fixed size, so that the cache holds at most one rendered file per page and size.
    /// A width above the largest size is rendered at <see cref="ImageRequest.MaxSide"/>.
    /// </summary>
    /// <param name="width">The requested width in pixels, or <c>null</c> for the original size.</param>
    /// <returns>The width to render at, or <c>null</c> for the original size.</returns>
    private static int? BucketWidth(int? width) => ComicPageCache.BucketWidth(width);

    private static IResult CachedPageResult(HttpContext context, string cachePath, string cacheKey, DateTimeOffset sourceModified)
    {
        var etag = $"\"{cacheKey}\"";
        context.Response.Headers.ETag = etag;
        context.Response.Headers.LastModified = sourceModified.ToString("R", CultureInfo.InvariantCulture);
        context.Response.Headers.CacheControl = "private, max-age=86400, must-revalidate";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        var tags = context.Request.Headers.IfNoneMatch.ToString().Split(',').Select(value => value.Trim());
        if (tags.Any(value => value == "*" || string.Equals(value.StartsWith("W/", StringComparison.Ordinal) ? value[2..] : value, etag, StringComparison.Ordinal)))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        return Results.File(cachePath, "image/webp");
    }

    private static async Task<IResult> GetProgressAsync(Guid id, ClaimsPrincipal user, IItemBrowseQueries browse,
        IMediaItemRepository items, IComicStore comics, CancellationToken cancellationToken)
    {
        if (!TryProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await VisibleIssueAsync(id, user, browse, items, comics, cancellationToken).ConfigureAwait(false) is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var progress = await comics.GetReadingProgressAsync(profileId, id, cancellationToken).ConfigureAwait(false);
        return progress is null ? ProblemResult.From(MediaItemErrors.NotFound(id)) : Results.Ok(ToDto(progress));
    }

    private static async Task<IResult> PutProgressAsync(Guid id, SaveComicProgressRequest request, ClaimsPrincipal user,
        IItemBrowseQueries browse, IMediaItemRepository items, IComicStore comics, TimeProvider time, CancellationToken cancellationToken)
    {
        if (!TryProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var visible = await VisibleIssueAsync(id, user, browse, items, comics, cancellationToken).ConfigureAwait(false);
        if (visible is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var count = visible.Value.Issue.Pages.Count;
        if (request.Page < 1 || request.PageCount != count || request.Page > count)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]>
            {
                ["page"] = ["Page must be between 1 and the issue's page count."],
                ["pageCount"] = ["Page count must match the issue's current page count."],
            });
        }

        var progress = new ComicReadingProgress(profileId, id, request.Page, count, time.GetUtcNow());
        await comics.SaveReadingProgressAsync(progress, cancellationToken).ConfigureAwait(false);
        return Results.Ok(ToDto(progress));
    }

    private static async Task<IResult> ContinueReadingAsync(ClaimsPrincipal user, IComicReadingQueries queries, CancellationToken cancellationToken, int limit = 20)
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

    private static async Task<(MediaItem Item, ComicDetails Issue)?> VisibleIssueAsync(Guid id, ClaimsPrincipal user,
        IItemBrowseQueries browse, IMediaItemRepository items, IComicStore comics, CancellationToken cancellationToken)
    {
        if (!TryProfile(user, out var profileId)
            || await browse.GetAsync(id, profileId, cancellationToken).ConfigureAwait(false) is not { } browseItem
            || browseItem.Kind != ItemKind.ComicIssue)
        {
            return null;
        }

        var item = await items.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        var issue = await comics.GetIssueAsync(id, cancellationToken).ConfigureAwait(false);
        return item is null || issue is null ? null : (item, issue);
    }

    private static bool TryProfile(ClaimsPrincipal user, out Guid profileId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);

    private static ComicReadingProgressDto ToDto(ComicReadingProgress progress) =>
        new(progress.Page, progress.PageCount, progress.UpdatedAt);

    private static string PageTypeName(PageType type) => JsonNamingPolicy.CamelCase.ConvertName(type.ToString());
}
