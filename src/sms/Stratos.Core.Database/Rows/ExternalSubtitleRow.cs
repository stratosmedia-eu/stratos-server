// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Subtitles;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>subtitle_files</c>.</summary>
public sealed class ExternalSubtitleRow
{
    /// <summary>The columns in the order of <see cref="From"/>, for SELECT and INSERT.</summary>
    public const string Columns = "media_item_id, path, codec, language, title, is_forced, is_hearing_impaired, is_default, size_bytes, modified_at";

    /// <summary>Gets or sets the identifier of the item.</summary>
    public Guid MediaItemId { get; set; }

    /// <summary>Gets or sets the path relative to the item's root.</summary>
    public required string Path { get; set; }

    /// <summary>Gets or sets the codec name.</summary>
    public required string Codec { get; set; }

    /// <summary>Gets or sets the language code.</summary>
    public string? Language { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets a value indicating whether the file holds forced subtitles.</summary>
    public bool IsForced { get; set; }

    /// <summary>Gets or sets a value indicating whether the file is for the hearing impaired.</summary>
    public bool IsHearingImpaired { get; set; }

    /// <summary>Gets or sets a value indicating whether the file name marks it as the default.</summary>
    public bool IsDefault { get; set; }

    /// <summary>Gets or sets the size of the file in bytes.</summary>
    public long SizeBytes { get; set; }

    /// <summary>Gets or sets when the file last changed.</summary>
    public DateTimeOffset ModifiedAt { get; set; }

    /// <summary>Describes a subtitle file for a write statement.</summary>
    /// <param name="subtitle">The subtitle file.</param>
    /// <returns>The row.</returns>
    public static ExternalSubtitleRow From(ExternalSubtitle subtitle)
    {
        ArgumentNullException.ThrowIfNull(subtitle);
        return new()
        {
            MediaItemId = subtitle.ItemId,
            Path = subtitle.Path,
            Codec = subtitle.Codec,
            Language = subtitle.Language,
            Title = subtitle.Title,
            IsForced = subtitle.IsForced,
            IsHearingImpaired = subtitle.IsHearingImpaired,
            IsDefault = subtitle.IsDefault,
            SizeBytes = subtitle.SizeBytes,
            ModifiedAt = subtitle.ModifiedAt,
        };
    }

    /// <summary>Rebuilds the subtitle file.</summary>
    /// <returns>The subtitle file.</returns>
    public ExternalSubtitle ToEntity() =>
        new(MediaItemId, Path, Codec, Language, Title, IsForced, IsHearingImpaired, IsDefault, SizeBytes, ModifiedAt);

    /// <summary>
    /// Builds the one track list of an item (SUB-01.2): the streams of its file, then the external subtitles with the
    /// indexes of <see cref="SubtitleTrackIndex"/>.
    /// </summary>
    /// <param name="streams">The rows of the file's streams.</param>
    /// <param name="subtitles">The external subtitle rows, ordered by path.</param>
    /// <returns>The streams as the read model, external subtitles last.</returns>
    public static IReadOnlyList<MediaStreamDto> Merge(IEnumerable<MediaStreamRow> streams, IReadOnlyList<ExternalSubtitleRow>? subtitles)
    {
        ArgumentNullException.ThrowIfNull(streams);
        var embedded = streams.ToArray();
        var dtos = embedded.Select(stream => stream.ToDto()).ToList();
        if (subtitles is not { Count: > 0 })
        {
            return dtos;
        }

        var indexes = SubtitleTrackIndex.Assign(embedded.Select(stream => stream.StreamIndex), [.. subtitles.Select(subtitle => subtitle.Path)]);
        for (var position = 0; position < subtitles.Count; position++)
        {
            var subtitle = subtitles[position];
            dtos.Add(new MediaStreamDto
            {
                Index = indexes[position],
                Kind = MediaStreamKind.Subtitle,
                Codec = subtitle.Codec,
                Language = subtitle.Language,
                LanguageTag = subtitle.Language,
                Title = subtitle.Title,
                IsDefault = subtitle.IsDefault,
                IsForced = subtitle.IsForced,
                IsHearingImpaired = subtitle.IsHearingImpaired,
                NeedsBurnIn = SubtitleCodecs.IsImage(subtitle.Codec),
                IsExternal = true,
            });
        }

        return dtos;
    }
}
