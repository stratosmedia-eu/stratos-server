// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Ebooks.Scanning;

/// <summary>
/// Resolves an EPUB or PDF to a book, one item per file, titled by its file name until the metadata stage reads the
/// title the file carries.
/// </summary>
internal sealed class EbookItemResolver : IItemResolver
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Ebook;

    /// <inheritdoc/>
    public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsDirectory || EbookFileTypes.GetFormat(entry.Name) is null)
        {
            return ValueTask.FromResult<ItemResolution?>(null);
        }

        var title = Path.GetFileNameWithoutExtension(entry.Name).Replace('_', ' ').Trim();
        title = title.Length is > 0 and <= ItemIdentity.MaxTitleLength ? title : entry.Name[..Math.Min(entry.Name.Length, ItemIdentity.MaxTitleLength)];
        return ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Book, title)));
    }
}
