// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Scanning;

/// <summary>What the library scan does with one entry, as decided by the media type's <see cref="IMediaScanner"/>.</summary>
public enum ScanDecision
{
    /// <summary>
    /// Leave it out. A skipped folder is not entered, so nothing below it is seen. This is the default
    /// value: an entry is part of a library only when the scanner says so.
    /// </summary>
    Skip,

    /// <summary>Enter the folder and inspect what is inside. For a file this means the same as <see cref="Skip"/>.</summary>
    Descend,

    /// <summary>
    /// Hand the entry to the <see cref="IItemResolver"/> as one candidate item. A folder with this decision
    /// is the item itself (a disc folder, a comic made of loose page images) and is not entered.
    /// </summary>
    Resolve,
}
