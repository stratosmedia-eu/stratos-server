// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;

namespace Stratos.Core.Database;

/// <summary>
/// Decides which language's alphabet orders the titles a profile sees (I18N-04): the profile's language, or the server's
/// when the profile follows it.
/// </summary>
/// <remarks>
/// The default order is the general Unicode one (č, ć, đ, š, ž as variants of c, d, s, z), which the title index serves.
/// Croatian has its own alphabet (<c>c &lt; č &lt; ć</c>, <c>d &lt; đ</c>, <c>s &lt; š</c>, <c>z &lt; ž</c>); a profile in
/// Croatian is sorted per request with the Croatian collation (I18N-R1). Other languages keep the default order until
/// somebody needs them: add them here and in each provider's collation list.
/// </remarks>
public static class SortLanguage
{
    /// <summary>The tag of the only language with an order of its own so far.</summary>
    public const string Croatian = "hr";

    /// <summary>Picks the language whose order applies.</summary>
    /// <param name="profileLanguage">The profile's language tag, or <c>null</c> when it follows the server.</param>
    /// <param name="serverLanguageJson">The stored server setting <c>server.language</c>, a JSON string such as <c>"hr"</c>; <c>null</c> when unset.</param>
    /// <returns>The primary language when it has an order of its own (<see cref="Croatian"/>); otherwise <c>null</c>, the default order.</returns>
    public static string? Resolve(string? profileLanguage, string? serverLanguageJson)
    {
        var tag = profileLanguage;
        if (string.IsNullOrWhiteSpace(tag) && serverLanguageJson is not null)
        {
            try
            {
                tag = JsonSerializer.Deserialize<string>(serverLanguageJson);
            }
            catch (JsonException)
            {
                tag = null;
            }
        }

        var primary = tag?.Trim().Split('-', '_')[0].ToLowerInvariant();
        return primary == Croatian ? Croatian : null;
    }
}

/// <summary>What the title queries read to decide the order: the languages of a profile and of the server.</summary>
public sealed class SortLanguageRow
{
    /// <summary>Gets or sets the profile's language, or <c>null</c> when it follows the server.</summary>
    public string? ProfileLanguage { get; set; }

    /// <summary>Gets or sets the server's language setting as JSON text, or <c>null</c> when it is not set.</summary>
    public string? ServerLanguage { get; set; }
}
