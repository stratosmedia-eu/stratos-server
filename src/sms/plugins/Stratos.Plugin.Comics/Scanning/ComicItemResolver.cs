// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Comics.Scanning;

/// <summary>
/// Resolves a comic file to an issue (kind <c>comicIssue</c>), from its path alone. A file in a folder belongs to the
/// series that folder is (kind <c>comicSeries</c>, created once per folder); a file in the root stands alone. The number
/// is read from <c>#12</c>, <c>Vol. 3</c> / <c>v03</c>, or else the last number in the name that is not a year in
/// brackets. ComicInfo.xml, read by the archive stage, corrects all of it.
/// </summary>
internal sealed partial class ComicItemResolver : IItemResolver
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Comic;

    /// <inheritdoc/>
    public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsDirectory || ComicFileTypes.GetFormat(entry.Name) is null)
        {
            return ValueTask.FromResult<ItemResolution?>(null);
        }

        var name = Path.GetFileNameWithoutExtension(entry.Name).Replace('_', ' ').Trim();
        var title = Bounded(name.Length > 0 ? name : entry.Name);
        var segments = entry.Path.Split('/');
        var series = segments.Length > 1 && Bounded(segments[^2].Trim()) is { Length: > 0 } folder
            ? new ItemIdentity(ItemKind.ComicSeries, folder)
            : null;
        return ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.ComicIssue, title)
        {
            IndexNumber = Number(name),
            Parent = series,
        }));
    }

    /// <summary>Reads an issue or volume number from a file name.</summary>
    /// <param name="name">The name without extension.</param>
    /// <returns>The number, or <c>null</c>.</returns>
    internal static int? Number(string name)
    {
        var match = Hash().Match(name);
        if (!match.Success)
        {
            match = Volume().Match(name);
        }

        if (!match.Success)
        {
            // The last number outside brackets: "Saga 054 (2018) (Digital)" is 54, not 2018.
            match = LastNumber().Matches(Brackets().Replace(name, " ")).LastOrDefault() ?? Match.Empty;
        }

        return match.Success && int.TryParse(match.Groups["n"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number < 100_000 ? number : null;
    }

    private static string Bounded(string value) => value.Length <= ItemIdentity.MaxTitleLength ? value : value[..ItemIdentity.MaxTitleLength];

    [GeneratedRegex(@"#\s*(?<n>[0-9]{1,5})(?![0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex Hash();

    [GeneratedRegex(@"(?:^|[\s.\-])(?:v|vol\.?|volume)\s*(?<n>[0-9]{1,5})(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Volume();

    [GeneratedRegex(@"(?<![0-9])(?<n>[0-9]{1,5})(?![0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex LastNumber();

    [GeneratedRegex(@"[(\[][^)\]]*[)\]]", RegexOptions.CultureInvariant)]
    private static partial Regex Brackets();
}
