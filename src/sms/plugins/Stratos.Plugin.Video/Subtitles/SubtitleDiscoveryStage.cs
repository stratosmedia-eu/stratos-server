// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Core.Subtitles;
using Stratos.Plugin.Video.Naming;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Subtitles;

/// <summary>
/// The probing phase for subtitle files (SUB-01.1): lists the folder of an item's video, and its <c>Subs</c> or
/// <c>Subtitles</c> subfolder, through the storage provider of the root (so a share on a NAS works), and stores the files
/// whose names belong to the video, with the downloads the server keeps for it (<see cref="IDownloadedSubtitleFiles"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Which file belongs to which video.</b> A subtitle belongs to the video whose name is the longest start of its
/// name, so <c>Movie 2.hr.srt</c> is not taken for <c>Movie.mkv</c> when <c>Movie 2.mkv</c> is in the same folder. A
/// <c>.sub</c> next to an <c>.idx</c> of the same name is half of a VobSub pair; only the <c>.idx</c> is listed.
/// </para>
/// <para>
/// <b>When it runs.</b> With the scan phases of an item, that is when the item is new or its video changed. A subtitle
/// added later is found by the next scan that handles the item again.
/// </para>
/// <para><b>Failures.</b> A share that cannot be reached fails the phase (it is retried); a missing folder means no subtitles.</para>
/// </remarks>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="storageProviders">The storage providers; one reads each kind of root.</param>
/// <param name="downloads">The downloaded subtitles the server keeps itself; they stay listed (BAB-02.2).</param>
/// <param name="store">Stores the files found.</param>
internal sealed class SubtitleDiscoveryStage(
    IStorageRootResolver rootResolver, IEnumerable<IStorageProvider> storageProviders, IDownloadedSubtitleFiles downloads, IExternalSubtitleStore store) : IScanStage
{
    private static readonly string[] _subtitleFolders = ["subs", "subtitles", "sub", "subtitle"];

    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.Probing;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Video || item.RootId is not { } rootId || item.Path is not { } path || !StoragePath.IsValid(path))
        {
            return Result.Success();
        }

        var libraryRoot = library.Roots.FirstOrDefault(each => each.Id == rootId);
        var provider = libraryRoot is null ? null : storageProviders.FirstOrDefault(candidate => candidate.Kind == libraryRoot.Kind);
        if (libraryRoot is null || provider is null || !VideoFileTypes.IsVideoFile(path))
        {
            return Result.Success();
        }

        var root = await rootResolver.ResolveAsync(libraryRoot, cancellationToken).ConfigureAwait(false);
        var fileName = StoragePath.GetName(path);
        var directory = path.Length > fileName.Length ? path[..(path.Length - fileName.Length - 1)] : StoragePath.Root;
        var listing = await provider.ListAsync(root, directory, cancellationToken).ConfigureAwait(false);
        if (listing.IsFailure)
        {
            return Fail(listing.Error);
        }

        var videoNames = listing.Value
            .Where(entry => !entry.IsDirectory && VideoFileTypes.IsVideoFile(entry.Name))
            .Select(entry => Path.GetFileNameWithoutExtension(entry.Name))
            .ToArray();
        var videoName = Path.GetFileNameWithoutExtension(fileName);
        var candidates = listing.Value.Where(entry => !entry.IsDirectory).ToList();
        foreach (var folder in listing.Value.Where(entry => entry.IsDirectory && _subtitleFolders.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)))
        {
            var inner = await provider.ListAsync(root, folder.Path, cancellationToken).ConfigureAwait(false);
            if (inner.IsFailure)
            {
                if (StorageErrors.IsOffline(inner.Error))
                {
                    return inner.Error;
                }

                continue;
            }

            candidates.AddRange(inner.Value.Where(entry => !entry.IsDirectory));
        }

        var found = new List<ExternalSubtitle>();
        foreach (var entry in candidates)
        {
            // OREQ-05: a language-coded file without the video's name ("en.srt") belongs to the only video of the folder.
            SidecarSubtitle? parsed = null;
            var named = SidecarSubtitleName.TryParse(entry.Name, videoName, out var byName);
            if (named)
            {
                parsed = byName;
            }
            else if (videoNames.Length == 1 && SidecarSubtitleName.TryParseLoneFile(entry.Name, out var lone))
            {
                parsed = lone;
            }

            if (parsed is null
                || (named && BelongsToLongerName(entry.Name, videoName, videoNames))
                || (parsed.Codec == "microdvd" && candidates.Any(other => IsIdxOf(other, entry))))
            {
                continue;
            }

            found.Add(new ExternalSubtitle(
                item.Id, entry.Path, parsed.Codec, parsed.Language, parsed.Title, parsed.IsForced, parsed.IsHearingImpaired, parsed.IsDefault, entry.Size, entry.ModifiedAt));
        }

        // Downloads the library could not take are named after their language alone, so a renamed video keeps them.
        foreach (var file in await downloads.ListAsync(item.Id, cancellationToken).ConfigureAwait(false))
        {
            if (SidecarSubtitleName.TryParseLoneFile(file.Name, out var parsed))
            {
                found.Add(new ExternalSubtitle(
                    item.Id, DownloadedSubtitlePath.For(file.Name), parsed.Codec, parsed.Language, parsed.Title, parsed.IsForced, parsed.IsHearingImpaired, parsed.IsDefault,
                    file.SizeBytes, file.ModifiedAt));
            }
        }

        await store.ReplaceAsync(item.Id, [.. found.OrderBy(subtitle => subtitle.Path, StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    // "Movie 2.hr.srt" also starts with "Movie", but Movie 2.mkv in the same folder is the better owner.
    private static bool BelongsToLongerName(string subtitleName, string videoName, string[] videoNames) =>
        videoNames.Any(other => other.Length > videoName.Length
            && other.StartsWith(videoName, StringComparison.OrdinalIgnoreCase)
            && SidecarSubtitleName.TryParse(subtitleName, other, out _));

    private static bool IsIdxOf(StorageEntry candidate, StorageEntry sub) =>
        string.Equals(Path.GetExtension(candidate.Name), ".idx", StringComparison.OrdinalIgnoreCase)
        && string.Equals(candidate.Path[..^4], sub.Path[..^4], StringComparison.OrdinalIgnoreCase);

    // A missing folder is "no subtitles"; a share that cannot be reached is a reason to try again later.
    private static Result Fail(Error error) =>
        error.Kind is ErrorKind.NotFound or ErrorKind.Validation ? Result.Success() : error;
}
