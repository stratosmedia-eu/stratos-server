// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Scanning;

/// <summary>The errors of the library scan. Codes start with <c>scan.</c>.</summary>
public static class ScanErrors
{
    /// <summary>Gets the error for a stage that threw: a bug in the stage, kept to its item.</summary>
    public static Error StageFailed { get; } = Error.Unexpected(
        "scan.stageFailed",
        "A stage of the scan failed for this item. It is retried later.");

    /// <summary>Creates the error for a library whose media type has no scanner or resolver on this server.</summary>
    /// <param name="mediaType">The media type of the library.</param>
    /// <returns>An <see cref="ErrorKind.Unprocessable"/> error.</returns>
    public static Error NoScanner(MediaType mediaType) => Error.Unprocessable(
        "scan.noScanner",
        $"No enabled plugin scans {mediaType} libraries. Enable one and restart the server.");

    /// <summary>Creates the error for a root or folder that the request names but the library does not have.</summary>
    /// <param name="rootId">The root that was asked for.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error RootNotFound(Guid rootId) => Error.NotFound(
        "scan.rootNotFound",
        $"The library has no root with ID '{rootId}'.");

    /// <summary>Gets the error for a library that is being scanned already: one scan at a time per library.</summary>
    public static Error AlreadyRunning { get; } = Error.Conflict(
        "scan.alreadyRunning",
        "This library is being scanned already. Wait for the scan to finish.");

    /// <summary>Gets the error for a folder that is not a valid path below a root.</summary>
    public static Error FolderInvalid { get; } = Error.Validation(
        "scan.folderInvalid",
        "The folder to scan is a path below the root, with '/' between names and no '.' or '..'.");
}
