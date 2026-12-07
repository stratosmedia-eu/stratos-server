// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Abstractions.Scanning;

/// <summary>
/// One file or folder below a library root, as the scan found it.
/// </summary>
/// <remarks>
/// An entry is all a scanner or resolver gets: the decision is made from the path, never by opening the
/// file. That keeps a scan of a network share fast, and it is what lets the same contract be served by an
/// out-of-process plugin.
/// </remarks>
public sealed record ScanEntry
{
    /// <summary>Initializes a new instance of the <see cref="ScanEntry"/> class.</summary>
    /// <param name="path">
    /// The path relative to the library root, with <c>/</c> between segments on every operating system and
    /// no leading slash: <c>Dune (2021)/Dune (2021).mkv</c>.
    /// </param>
    /// <param name="isDirectory"><c>true</c> for a folder, <c>false</c> for a file.</param>
    /// <param name="sizeBytes">The size of a file in bytes; <c>null</c> for a folder or when the storage does not report it.</param>
    /// <param name="content">What a video library holds. Other media types leave this unset.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="path"/> is empty or starts with a slash, or <paramref name="sizeBytes"/> is negative.
    /// </exception>
    public ScanEntry(string path, bool isDirectory, long? sizeBytes = null, LibraryContent? content = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path[0] == '/')
        {
            throw new ArgumentException("A scan entry path is relative to its library root and has no leading slash.", nameof(path));
        }

        if (sizeBytes < 0)
        {
            throw new ArgumentException("A size cannot be negative.", nameof(sizeBytes));
        }

        Path = path;
        IsDirectory = isDirectory;
        SizeBytes = sizeBytes;
        Content = content;
    }

    /// <summary>Gets the path relative to the library root, with <c>/</c> between segments.</summary>
    public string Path { get; }

    /// <summary>Gets a value indicating whether the entry is a folder.</summary>
    public bool IsDirectory { get; }

    /// <summary>Gets the size of a file in bytes, or <c>null</c> for a folder or when it is not known.</summary>
    public long? SizeBytes { get; }

    /// <summary>
    /// Gets what the library of the entry holds, as its owner set it. A resolver that knows more than a path says
    /// (a film library has no episodes) uses it; a resolver for another media type ignores it.
    /// </summary>
    public LibraryContent? Content { get; }

    /// <summary>Gets the last segment of <see cref="Path"/>: the file or folder name.</summary>
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];
}
