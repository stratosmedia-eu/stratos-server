// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.People;
using Stratos.Core.Results;
using Stratos.Plugin.Video.Metadata.Tmdb;

namespace Stratos.Plugin.Video.People;

/// <summary>Fetches a person's record from TMDb (VID-08.2c), with the TMDb client and its key, rate limit and address guard.</summary>
/// <param name="tmdb">The TMDb client.</param>
internal sealed class TmdbPersonSource(TmdbClient tmdb) : IPersonRecordSource
{
    private const string DateFormat = "yyyy-MM-dd";

    /// <inheritdoc/>
    public async Task<Result<PersonRecord>> FetchAsync(PersonRecord current, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!current.ExternalIds.TryGetValue("tmdb", out var text) || !long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var tmdbId))
        {
            return Error.NotFound("person.noSourceId", "The person has no TMDb identifier to fetch by.");
        }

        var response = await tmdb.GetAsync<TmdbPersonDetails>($"person/{tmdbId.ToString(CultureInfo.InvariantCulture)}?language={TmdbLanguage.Fallback}", cancellationToken).ConfigureAwait(false);
        if (response.Outcome != TmdbOutcome.Ok || response.Value is not { } details)
        {
            return Error.Unexpected("person.sourceUnavailable", "TMDb could not give the person's record now.");
        }

        var ids = new Dictionary<string, string>(current.ExternalIds, StringComparer.Ordinal) { ["tmdb"] = tmdbId.ToString(CultureInfo.InvariantCulture) };
        if (!string.IsNullOrWhiteSpace(details.ImdbId))
        {
            ids["imdb"] = details.ImdbId.Trim();
        }

        return new PersonRecord(
            current.Id,
            string.IsNullOrWhiteSpace(details.Name) ? current.Name : details.Name.Trim(),
            Trimmed(details.Biography),
            ParseDate(details.Birthday),
            ParseDate(details.Deathday),
            Trimmed(details.PlaceOfBirth),
            Trimmed(details.KnownForDepartment),
            ids,
            current.SocialLinks,
            null);
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static DateOnly? ParseDate(string? text) =>
        DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
