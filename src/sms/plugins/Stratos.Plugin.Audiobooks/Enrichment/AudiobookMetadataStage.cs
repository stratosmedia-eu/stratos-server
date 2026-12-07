// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Probing;
using Stratos.Plugin.Audiobooks.Data;
using Stratos.Plugin.Audiobooks.Model;
using Stratos.Plugin.Audiobooks.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Audiobooks.Enrichment;

internal sealed class AudiobookMetadataStage(
    IMediaProber prober, IMediaInputResolver inputs, IMediaItemRepository items, IScanStore scan,
    IAudiobookStore books, IStorageRootResolver rootResolver, IEnumerable<IStorageProvider> storage, IIdGenerator ids, IEventPublisher events, TimeProvider time) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        if (library.MediaType != MediaType.Audiobook || item.Kind != ItemKind.Audiobook || item.RootId is null || item.Path is null)
        {
            return Result.Success();
        }

        var files = new List<(LibraryRoot Root, ScannedFile File)>();
        foreach (var root in library.Roots)
        {
            var known = await scan.ListFilesAsync(root.Id, cancellationToken).ConfigureAwait(false);
            files.AddRange(known.Where(file => file.ItemId == item.Id && file.MissingSince is null).Select(file => (root, file)));
        }

        if (files.Count == 0 && library.Roots.FirstOrDefault(root => root.Id == item.RootId) is { } ownRoot)
        {
            files.Add((ownRoot, new ScannedFile(item.Id, item.Path, null, null, null)));
        }

        var ordered = files.OrderBy(file => file.File.Path, AudiobookFileOrder.Instance).ToArray();
        var timeline = new List<BookFile>();
        var chapters = new List<BookChapter>();
        var tags = new List<BookFileTags>();
        long offset = 0;
        foreach (var (root, file) in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var storageRoot = await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false);
            var resolved = await inputs.ResolveAsync(storageRoot, file.Path, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (resolved.IsFailure) return resolved.Error;
            using var lease = resolved.Value;
            var probe = await prober.ProbeAsync(lease.Input, cancellationToken).ConfigureAwait(false);
            if (probe.IsFailure) return probe.Error;
            if (probe.Value.DurationMs is not { } duration || duration <= 0) continue;
            var provider = storage.FirstOrDefault(candidate => candidate.Kind == root.Kind);
            if (provider is null) return StorageErrors.NotFound;
            var opened = await provider.OpenReadAsync(storageRoot, file.Path, cancellationToken).ConfigureAwait(false);
            if (opened.IsFailure) return opened.Error;
            BookFileTags tagged;
            await using (opened.Value.ConfigureAwait(false))
            {
                tagged = await Task.Run(() => AudiobookTagReader.Read(opened.Value, file.Path, duration), cancellationToken).ConfigureAwait(false);
            }

            tags.Add(tagged);
            IReadOnlyList<BookChapter> local = Normalize(probe.Value.Chapters, duration);
            if (local.Count == 0) local = tagged.Chapters;
            if (local.Count == 0)
            {
                var cue = await ReadCueAsync(provider, storageRoot, file.Path, cancellationToken).ConfigureAwait(false);
                if (cue.IsFailure) return cue.Error;
                local = CueSheetParser.Parse(cue.Value, duration);
            }

            if (local.Count == 0)
            {
                local = [new BookChapter(tagged.Title ?? Path.GetFileNameWithoutExtension(file.Path), 0, duration)];
            }

            timeline.Add(new BookFile(file.PartId, duration));
            chapters.AddRange(local.Select(chapter => chapter with { StartMs = checked(chapter.StartMs + offset), EndMs = checked(chapter.EndMs + offset) }));
            offset = checked(offset + duration);
        }

        // Unknown lengths must not silently remove an existing book's files or chapters.
        if (timeline.Count != ordered.Length || timeline.Count == 0) return Result.Success();
        var previous = await books.GetBookAsync(item.Id, cancellationToken).ConfigureAwait(false);
        var created = previous is null ? AudiobookDetails.Create(item.Id, library.Id, timeline, chapters) : previous.WithTimeline(timeline, chapters);
        if (created.IsFailure) return created.Error;
        var folders = item.Path.Split('/')[..^1];
        if (folders.Length > 1 && IsDiscFolder(folders[^1])) folders = folders[..^1];
        var guess = BookFolderPattern.Guess(folders);
        var authors = tags.SelectMany(tag => tag.Authors).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (authors.Length == 0 && guess?.Author is { } author) authors = [author];
        var narrators = tags.SelectMany(tag => tag.Narrators).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var details = created.Value with
        {
            AuthorIds = authors.Length == 0 ? created.Value.AuthorIds : await PeopleAsync(library.Id, authors, cancellationToken).ConfigureAwait(false),
            NarratorIds = narrators.Length == 0 ? created.Value.NarratorIds : await PeopleAsync(library.Id, narrators, cancellationToken).ConfigureAwait(false),
        };
        var seriesName = tags.Select(tag => tag.Series).FirstOrDefault(value => value is not null) ?? guess?.Series;
        if (seriesName is not null)
        {
            var series = await books.EnsureSeriesAsync(BookSeries.FromName(ids.NewId(), library.Id, seriesName, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
            var position = tags.Select(tag => tag.SeriesPosition).FirstOrDefault(value => value is not null)
                ?? guess?.SeriesPosition?.ToString(CultureInfo.InvariantCulture);
            details = details with { Series = [new BookSeriesEntry(series.Id, position)] };
        }

        await books.SaveBookAsync(details, cancellationToken).ConfigureAwait(false);
        // A root-level single file has no folder grouping key to preserve. Folder books keep the resolver's title:
        // changing it breaks discovery of further files, which currently matches on that title.
        var title = folders.Length == 0 ? tags.Select(tag => tag.Album ?? tag.Title).FirstOrDefault(value => value is not null) : null;
        var changed = item.WithDuration(offset);
        if (changed.IsFailure) return changed.Error;
        var updated = changed.Value;
        if (title is not null && title != updated.Title)
        {
            var renamed = MediaItem.Create(updated.Id, updated.LibraryId, updated.Kind, title, updated.DateAdded, updated.ParentId,
                year: updated.Year, rootId: updated.RootId, path: updated.Path, durationMs: updated.DurationMs,
                externalIds: updated.ExternalIds, ratings: updated.Ratings, dateModified: time.GetUtcNow(), indexNumber: updated.IndexNumber, indexNumberEnd: updated.IndexNumberEnd);
            if (renamed.IsFailure) return renamed.Error;
            updated = renamed.Value;
        }

        var saved = await items.UpdateAsync(updated, cancellationToken).ConfigureAwait(false);
        if (saved.IsSuccess) await events.PublishAsync(new ItemUpdated(item.Id, library.Id, item.Kind, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return saved;
    }

    internal static IReadOnlyList<BookChapter> Normalize(IReadOnlyList<MediaChapter> source, long duration)
    {
        var answer = new List<BookChapter>();
        foreach (var chapter in source.OrderBy(chapter => chapter.StartMs).Take(1000))
        {
            var end = Math.Min(chapter.EndMs, duration);
            if (chapter.StartMs < 0 || end <= chapter.StartMs || (answer.Count > 0 && chapter.StartMs < answer[^1].EndMs)) continue;
            answer.Add(new BookChapter(BookText.Clean(chapter.Title) ?? $"Chapter {answer.Count + 1}", chapter.StartMs, end));
        }
        return answer;
    }

    private async Task<IReadOnlyList<Guid>> PeopleAsync(Guid library, IEnumerable<string> names, CancellationToken ct)
    {
        var answer = new List<Guid>();
        foreach (var name in names)
        {
            var person = await books.EnsurePersonAsync(BookPerson.FromName(ids.NewId(), library, name, time.GetUtcNow()), ct).ConfigureAwait(false);
            answer.Add(person.Id);
        }
        return answer;
    }

    private static bool IsDiscFolder(string folder) => System.Text.RegularExpressions.Regex.IsMatch(folder, @"^(cd|dis[ck]|part)\s*[0-9]{1,3}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static async Task<Result<string>> ReadCueAsync(IStorageProvider provider, StorageRoot root, string path, CancellationToken ct)
    {
        var opened = await provider.OpenReadAsync(root, Path.ChangeExtension(path, ".cue"), ct).ConfigureAwait(false);
        if (opened.IsFailure) return opened.Error == StorageErrors.NotFound ? string.Empty : opened.Error;
        await using var stream = opened.Value;
        using var reader = new StreamReader(stream);
        var chars = new char[1024 * 1024 + 1];
        var count = await reader.ReadBlockAsync(chars.AsMemory(), ct).ConfigureAwait(false);
        return count > 1024 * 1024 ? string.Empty : new string(chars, 0, count);
    }
}
