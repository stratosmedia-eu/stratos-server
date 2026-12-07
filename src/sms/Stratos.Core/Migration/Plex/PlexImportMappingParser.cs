// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Stratos.Core.Results;

namespace Stratos.Core.Migration.Plex;

/// <summary>Reads the admin's mapping file: <c>{"roots":[{"plex":"/data/films","stratos":"/media/films"}],"accounts":[{"plex":2,"profile":"&lt;profile id&gt;"}]}</c>.</summary>
public static class PlexImportMappingParser
{
    /// <summary>Parses the mapping.</summary>
    /// <param name="json">The file's text.</param>
    /// <returns>The mapping, or <see cref="PlexImportErrors.MappingInvalid"/>.</returns>
    public static Result<PlexImportMapping> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var roots = new List<PlexRootMapping>();
            var accounts = new Dictionary<long, Guid>();
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return PlexImportErrors.MappingInvalid("the top level must be an object");
            }

            if (document.RootElement.TryGetProperty("roots", out var rootList) && rootList.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in rootList.EnumerateArray())
                {
                    var plex = Text(entry, "plex");
                    var stratos = Text(entry, "stratos");
                    if (string.IsNullOrWhiteSpace(plex) || string.IsNullOrWhiteSpace(stratos))
                    {
                        return PlexImportErrors.MappingInvalid("every root needs \"plex\" and \"stratos\"");
                    }

                    roots.Add(new PlexRootMapping(plex, stratos));
                }
            }

            if (document.RootElement.TryGetProperty("accounts", out var accountList) && accountList.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in accountList.EnumerateArray())
                {
                    if (!entry.TryGetProperty("plex", out var plex) || !plex.TryGetInt64(out var plexId)
                        || !Guid.TryParse(Text(entry, "profile"), CultureInfo.InvariantCulture, out var profile) || !accounts.TryAdd(plexId, profile))
                    {
                        return PlexImportErrors.MappingInvalid("every account needs a unique numeric \"plex\" and a \"profile\" ID");
                    }
                }
            }

            return new PlexImportMapping(roots, accounts);
        }
        catch (JsonException)
        {
            return PlexImportErrors.MappingInvalid("it is not valid JSON");
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
