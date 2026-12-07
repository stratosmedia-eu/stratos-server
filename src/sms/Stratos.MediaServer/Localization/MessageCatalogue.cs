// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using System.Text.Json;

namespace Stratos.MediaServer.Localization;

/// <summary>
/// The strings of <c>src/shared/i18n</c>, one language file each, read from the resources of the server (I18N-04). English
/// is the source and the fallback of every other language.
/// </summary>
internal sealed class MessageCatalogue
{
    /// <summary>The language every other language falls back to.</summary>
    public const string Source = "en";

    private const string ResourcePrefix = "i18n/";

    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _languages;

    /// <summary>Reads every language file embedded in the server.</summary>
    public MessageCatalogue()
        : this(Assembly.GetExecutingAssembly())
    {
    }

    /// <summary>Reads every language file embedded in an assembly.</summary>
    /// <param name="assembly">The assembly that holds the files as <c>i18n/&lt;tag&gt;.json</c>.</param>
    public MessageCatalogue(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        _languages = new(StringComparer.OrdinalIgnoreCase);
        foreach (var name in assembly.GetManifestResourceNames().Where(each => each.StartsWith(ResourcePrefix, StringComparison.Ordinal) && each.EndsWith(".json", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            var file = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
            var tag = name[ResourcePrefix.Length..^".json".Length];

            // "$status" and the other keys that start with $ describe the file; they are not strings.
            _languages[tag] = file.Where(pair => !pair.Key.StartsWith('$')).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        }
    }

    /// <summary>Gets the tags of the languages the server has strings for, such as <c>hr</c> and <c>pt-BR</c>.</summary>
    public IReadOnlyCollection<string> Languages => _languages.Keys;

    /// <summary>Finds the string of a key in a language.</summary>
    /// <param name="language">A tag from <see cref="Languages"/>.</param>
    /// <param name="key">The key, such as <c>error.library.notFound</c>.</param>
    /// <returns>The string, or <c>null</c> when that language has none (the caller uses the English text).</returns>
    public string? Find(string language, string key) =>
        _languages.TryGetValue(language, out var strings) && strings.TryGetValue(key, out var text) ? text : null;
}
