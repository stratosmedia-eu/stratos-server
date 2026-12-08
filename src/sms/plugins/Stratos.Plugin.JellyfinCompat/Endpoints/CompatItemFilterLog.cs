// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>Records the names of unsupported item list filters once per process at debug level.</summary>
internal static partial class CompatItemFilterLog
{
    private const int MaxReportedNames = 256;

    private static readonly HashSet<string> _handled = new(StringComparer.OrdinalIgnoreCase)
    {
        "ParentId", "Recursive", "IncludeItemTypes", "ExcludeItemTypes", "Ids", "SearchTerm",
        "NameStartsWith", "NameStartsWithOrGreater", "NameLessThan", "SortBy", "SortOrder",
        "Filters", "IsFavorite", "IsPlayed", "Genres", "GenreIds", "Years", "PersonIds", "Studios",
        "StudioIds", "OfficialRatings", "ArtistIds", "AnyProviderIdEquals", "CollapseBoxSetItems",
        "StartIndex", "Limit", "EnableTotalRecordCount", "Fields", "UserId", "ApiKey", "api_key",
        "EnableImages", "EnableImageTypes", "ImageTypeLimit", "EnableUserData",
    };

    private static readonly HashSet<string> _reported = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Logs new supported-shape names with values, keeping request values and bare keys out of logs.</summary>
    /// <param name="query">The item list parameters.</param>
    /// <param name="logger">The browse logger.</param>
    public static void Write(IQueryCollection query, ILogger logger)
    {
        if (!logger.IsEnabled(LogLevel.Debug))
        {
            return;
        }

        foreach (var (name, values) in query)
        {
            if (_handled.Contains(name) || name.Length is 0 or > 64 || !char.IsAsciiLetter(name[0])
                || name.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_')
                || !values.Any(value => !string.IsNullOrEmpty(value)) || (name.Length >= 16 && name.All(char.IsAsciiHexDigit)))
            {
                continue;
            }

            lock (_reported)
            {
                if (_reported.Count >= MaxReportedNames || !_reported.Add(name))
                {
                    continue;
                }
            }

            LogUnknownFilter(logger, name);
        }
    }

    [LoggerMessage(EventId = 4101, Level = LogLevel.Debug, Message = "Unsupported compat item list filter {FilterName}")]
    private static partial void LogUnknownFilter(ILogger logger, string filterName);
}
