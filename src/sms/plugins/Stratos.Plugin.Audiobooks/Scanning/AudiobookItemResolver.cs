// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Audiobooks.Scanning;

/// <summary>
/// Resolves an audio file to the audiobook it belongs to, from its path alone. A file directly in the library root is a
/// book of its own (<c>Dune.m4b</c>). A file in a folder belongs to the book that folder is: every file of
/// <c>Frank Herbert/Dune/01.mp3</c>, <c>02.mp3</c>, … is the book <c>Dune</c>, joined as parts of one item; a disc folder
/// (<c>Dune/CD 2/</c>) belongs to the book above it.
/// </summary>
/// <remarks>
/// Each file carries a part number (its leading number, else 1), which is what lets the scan join the files of one folder
/// into one item. The playing order, chapters, authors and series come from the files and their tags (ABK-02); here the
/// item only gets its title.
/// </remarks>
internal sealed partial class AudiobookItemResolver : IItemResolver
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Audiobook;

    /// <inheritdoc/>
    public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsDirectory || !AudiobookFileTypes.IsAudioFile(entry.Name))
        {
            return ValueTask.FromResult<ItemResolution?>(null);
        }

        var segments = entry.Path.Split('/');
        if (segments.Length == 1)
        {
            // A book of one file in the root: the file name is the title.
            var title = Path.GetFileNameWithoutExtension(entry.Name).Trim();
            return ValueTask.FromResult(Book(title.Length > 0 ? title : entry.Name, partNumber: null));
        }

        var folders = segments[..^1];
        var bookFolder = folders.Length > 1 && DiscFolder().IsMatch(folders[^1]) ? folders[^2] : folders[^1];
        var leading = LeadingNumber().Match(entry.Name);
        var part = leading.Success && int.TryParse(leading.Groups[1].ValueSpan, out var number) && number >= 1 ? number : 1;
        return ValueTask.FromResult(Book(bookFolder.Trim(), part));
    }

    private static ItemResolution? Book(string title, int? partNumber) =>
        title.Length is 0 or > ItemIdentity.MaxTitleLength
            ? null
            : new ItemResolution(new ItemIdentity(ItemKind.Audiobook, title)) { PartNumber = partNumber };

    // "CD 2", "Disc 1", "disk02", "Part 3": a folder that splits one book, not a book of its own.
    [GeneratedRegex(@"^(cd|dis[ck]|part)\s*[0-9]{1,3}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiscFolder();

    [GeneratedRegex(@"^\s*([0-9]{1,4})(?![0-9])")]
    private static partial Regex LeadingNumber();
}
