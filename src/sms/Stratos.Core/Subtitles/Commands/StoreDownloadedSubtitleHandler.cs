// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk;

namespace Stratos.Core.Subtitles.Commands;

/// <summary>
/// Keeps a downloaded subtitle (BAB-02.2): in the <c>Subtitles</c> folder beside its video, as
/// <c>&lt;video name&gt;.&lt;language&gt;[.forced].&lt;format&gt;</c>, where the scan finds it like any other. When the library cannot
/// be written, the file goes to the server's data folder instead and the reason is returned and logged. The track is listed
/// for the item at once.
/// </summary>
/// <remarks>
/// A file that is already there is never replaced: a second one of the same name gets a number before the extension.
/// An unreachable share is an error, not a reason to keep the file elsewhere: the same download can be tried again.
/// </remarks>
/// <param name="items">Finds the item.</param>
/// <param name="libraries">Finds its library and root.</param>
/// <param name="rootResolver">Turns the root into a storage root with its logon.</param>
/// <param name="providers">The storage providers; one reads each kind of root.</param>
/// <param name="writers">The storage writers, for the kinds of root that can be written.</param>
/// <param name="dataFiles">The server's own folder for what a library cannot take.</param>
/// <param name="subtitles">The list of subtitle files of each item.</param>
/// <param name="logger">Tells the server admin when a library could not be written.</param>
public sealed partial class StoreDownloadedSubtitleHandler(
    IMediaItemRepository items,
    ILibraryRepository libraries,
    IStorageRootResolver rootResolver,
    IEnumerable<IStorageProvider> providers,
    IEnumerable<IStorageWriter> writers,
    IDownloadedSubtitleFiles dataFiles,
    IExternalSubtitleStore subtitles,
    ILogger<StoreDownloadedSubtitleHandler> logger)
{
    /// <summary>The largest subtitle file that is kept, in bytes: what the server reads back (SUB-02).</summary>
    public const int MaxBytes = 8 * 1024 * 1024;

    /// <summary>The folder beside a video that downloaded subtitles go into.</summary>
    public const string FolderName = "Subtitles";

    // How many files of one language a video collects before the next download is refused.
    private const int MaxCopies = 50;

    private static readonly string[] _formats = ["srt", "ass", "ssa", "vtt"];

    /// <summary>Stores the subtitle.</summary>
    /// <param name="command">The subtitle and the item it is for.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Where it is now. Otherwise <see cref="MediaItemErrors.NotFound"/>, <see cref="SubtitleErrors.NoVideo"/>,
    /// <see cref="SubtitleErrors.LanguageUnknown"/>, <see cref="SubtitleErrors.FormatNotSupported"/>,
    /// <see cref="SubtitleErrors.ContentInvalid"/>, <see cref="SubtitleErrors.TooManyCopies"/>, or what the storage answers
    /// (an offline share, a missing folder).
    /// </returns>
    public async Task<Result<StoredSubtitle>> HandleAsync(StoreDownloadedSubtitle command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (LanguageCodes.NormalizeForFileName(command.Language) is not { } language)
        {
            return SubtitleErrors.LanguageUnknown;
        }

        var format = command.Format?.ToLowerInvariant() ?? string.Empty;
        if (!_formats.Contains(format, StringComparer.Ordinal))
        {
            return SubtitleErrors.FormatNotSupported;
        }

        if (!LooksLikeText(command.Content.Span))
        {
            return SubtitleErrors.ContentInvalid;
        }

        if (await items.GetByIdAsync(command.ItemId, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return MediaItemErrors.NotFound(command.ItemId);
        }

        var library = await libraries.GetByIdAsync(item.LibraryId, cancellationToken).ConfigureAwait(false);
        if (item is not { RootId: { } rootId, Path: { } path } || library is not { MediaType: MediaType.Video }
            || library.Roots.FirstOrDefault(each => each.Id == rootId) is not { } libraryRoot
            || providers.FirstOrDefault(each => each.Kind == libraryRoot.Kind) is not { } provider)
        {
            return SubtitleErrors.NoVideo;
        }

        var root = await rootResolver.ResolveAsync(libraryRoot, cancellationToken).ConfigureAwait(false);
        var fileName = StoragePath.GetName(path);
        var directory = path.Length > fileName.Length ? path[..(path.Length - fileName.Length - 1)] : StoragePath.Root;
        var listing = await provider.ListAsync(root, directory, cancellationToken).ConfigureAwait(false);
        if (listing.IsFailure)
        {
            return listing.Error;
        }

        // A video that is a folder (a disc) has no name of its own to give its subtitles.
        if (listing.Value.Any(entry => entry.IsDirectory && entry.Name == fileName))
        {
            return SubtitleErrors.NoVideo;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrWhiteSpace(stem))
        {
            // A video called ".mkv" has no name to give its subtitles.
            return SubtitleErrors.NoVideo;
        }

        var words = command.IsForced ? language + ".forced" : language;
        var writer = writers.FirstOrDefault(each => each.Kind == libraryRoot.Kind);
        string reason;
        if (writer is null)
        {
            reason = "The server cannot write to this kind of storage.";
        }
        else
        {
            // A folder that is there is used whatever its letters' case, so a case-sensitive disk gets no second one.
            var folders = listing.Value.Where(entry => entry.IsDirectory && string.Equals(entry.Name, FolderName, StringComparison.OrdinalIgnoreCase)).ToArray();
            var folder = StoragePath.Combine(directory, folders.FirstOrDefault(entry => entry.Name == FolderName)?.Name ?? folders.FirstOrDefault()?.Name ?? FolderName);
            var taken = await TakenNamesAsync(provider, root, folder, folders.Length > 0, cancellationToken).ConfigureAwait(false);
            var written = await WriteIntoLibraryAsync(writer, root, folder, $"{stem}.{words}", format, taken, command.Content, cancellationToken).ConfigureAwait(false);
            if (written.IsSuccess)
            {
                var stat = await provider.StatAsync(root, written.Value, cancellationToken).ConfigureAwait(false);
                if (stat.IsFailure)
                {
                    return stat.Error;
                }

                return await ListTrackAsync(item.Id, written.Value, StoragePath.GetName(written.Value), stem, stat.Value.Size, stat.Value.ModifiedAt, null, cancellationToken).ConfigureAwait(false);
            }

            if (written.Error != StorageErrors.NotWritable)
            {
                return written.Error;
            }

            reason = written.Error.Message;
        }

        // The folder of the data files is the item's own, so their names need no video name and survive a renamed video.
        var kept = await WriteIntoDataFolderAsync(item.Id, words, format, command.Content, cancellationToken).ConfigureAwait(false);
        if (kept.IsFailure)
        {
            return kept.Error;
        }

        LogKeptInDataFolder(logger, item.Id, libraryRoot.Id, reason);
        return await ListTrackAsync(
            item.Id, DownloadedSubtitlePath.For(kept.Value.Name), kept.Value.Name, null, kept.Value.SizeBytes, kept.Value.ModifiedAt, reason, cancellationToken).ConfigureAwait(false);
    }

    // Text with an end: no zero byte, unless a byte order mark says it is UTF-16 or UTF-32.
    private static bool LooksLikeText(ReadOnlySpan<byte> content) =>
        content.Length is > 0 and <= MaxBytes
        && (content is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] or [0, 0, 0xFE, 0xFF, ..] || !content.Contains((byte)0));

    private static string NameOf(string baseName, string format, int copy) => copy == 1 ? $"{baseName}.{format}" : $"{baseName}.{copy}.{format}";

    // The names in the Subtitles folder, listed once, so the next free number is picked without a write per guess. A folder
    // that cannot be listed is treated as not known: the write itself still refuses a name that is taken.
    private static async Task<HashSet<string>> TakenNamesAsync(
        IStorageProvider provider, StorageRoot root, string folder, bool exists, CancellationToken cancellationToken)
    {
        if (!exists)
        {
            return [];
        }

        var listed = await provider.ListAsync(root, folder, cancellationToken).ConfigureAwait(false);
        return listed.IsSuccess ? [.. listed.Value.Select(entry => entry.Name)] : [];
    }

    private static async Task<Result<string>> WriteIntoLibraryAsync(
        IStorageWriter writer, StorageRoot root, string folder, string baseName, string format, HashSet<string> taken, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var names = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        for (var copy = 1; copy <= MaxCopies; copy++)
        {
            if (names.Contains(NameOf(baseName, format, copy)))
            {
                continue;
            }

            var path = StoragePath.Combine(folder, NameOf(baseName, format, copy));
            var written = await writer.WriteFileAsync(root, path, content, overwrite: false, cancellationToken).ConfigureAwait(false);
            if (written.IsSuccess)
            {
                return path;
            }

            if (written.Error != StorageErrors.AlreadyExists)
            {
                return written.Error;
            }
        }

        return SubtitleErrors.TooManyCopies;
    }

    private async Task<Result<DownloadedSubtitleFile>> WriteIntoDataFolderAsync(
        Guid itemId, string baseName, string format, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        for (var copy = 1; copy <= MaxCopies; copy++)
        {
            var written = await dataFiles.WriteAsync(itemId, NameOf(baseName, format, copy), content, cancellationToken).ConfigureAwait(false);
            if (written.IsSuccess || written.Error != StorageErrors.AlreadyExists)
            {
                return written;
            }
        }

        return SubtitleErrors.TooManyCopies;
    }

    // Adds the file to the item's list, read from its name the way the scan reads it, so a later scan finds the same track.
    private async Task<Result<StoredSubtitle>> ListTrackAsync(
        Guid itemId, string path, string name, string? videoName, long sizeBytes, DateTimeOffset modifiedAt, string? reason, CancellationToken cancellationToken)
    {
        SidecarSubtitle parsed;
        if (videoName is null ? !SidecarSubtitleName.TryParseLoneFile(name, out parsed) : !SidecarSubtitleName.TryParse(name, videoName, out parsed))
        {
            throw new InvalidOperationException("A downloaded subtitle got a name the scan cannot read.");
        }

        var track = new ExternalSubtitle(
            itemId, path, parsed.Codec, parsed.Language, parsed.Title, parsed.IsForced, parsed.IsHearingImpaired, parsed.IsDefault, sizeBytes, modifiedAt);
        var listed = await subtitles.ListAsync(itemId, cancellationToken).ConfigureAwait(false);
        await subtitles.ReplaceAsync(
            itemId, [.. listed.Where(each => each.Path != path).Append(track).OrderBy(each => each.Path, StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        return new StoredSubtitle(track, reason);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A downloaded subtitle of item {ItemId} is kept in the server's data folder, because root {RootId} could not be written. {Reason}")]
    private static partial void LogKeptInDataFolder(ILogger logger, Guid itemId, Guid rootId, string reason);
}
