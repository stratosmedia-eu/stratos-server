// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Libraries;

/// <summary>The errors of the library area. Codes start with <c>library.</c>.</summary>
public static class LibraryErrors
{
    /// <summary>Gets the error for a library name that another library on the server already uses.</summary>
    public static Error NameTaken { get; } = Error.Conflict(
        "library.nameTaken",
        "Another library already has this name.");

    /// <summary>Gets the error for a library name that is empty, too long, or contains control characters.</summary>
    public static Error NameInvalid { get; } = Error.Validation(
        "library.nameInvalid",
        $"A library name has 1 to {Library.MaxNameLength} characters and no control characters.");

    /// <summary>Gets the error for a plugin identifier that is empty, too long, or contains white space.</summary>
    public static Error PluginIdInvalid { get; } = Error.Validation(
        "library.pluginIdInvalid",
        $"A plugin identifier has 1 to {Library.MaxPluginIdLength} characters and no white space.");

    /// <summary>Gets the error for a library without any root.</summary>
    public static Error RootRequired { get; } = Error.Validation(
        "library.rootRequired",
        "A library needs at least one root.");

    /// <summary>Gets the error for a library that lists the same root twice.</summary>
    public static Error RootDuplicate { get; } = Error.Validation(
        "library.rootDuplicate",
        "A library cannot contain the same root twice.");

    /// <summary>The upload has no picture in its file part.</summary>
    public static Error CoverMissing { get; } = Error.Validation(
        "library.coverMissing",
        "Send the picture as the file of the request.");

    /// <summary>The picture is over the upload limit (5 MB).</summary>
    public static Error CoverTooLarge { get; } = Error.Validation(
        "library.coverTooLarge",
        "A library picture is larger than 5 MB.");

    /// <summary>The bytes are not a JPEG, PNG or WebP picture (checked by their first bytes).</summary>
    public static Error CoverFormat { get; } = Error.Validation(
        "library.coverFormat",
        "A library picture must be a JPEG, PNG or WebP file.");

    /// <summary>Gets the error for a library with one root inside another of its roots.</summary>
    public static Error RootNested { get; } = Error.Validation(
        "library.rootNested",
        "A root of a library cannot lie inside another root of the same library. Keep the outer one.");

    /// <summary>Gets the error for a root location that carries a user name or password.</summary>
    public static Error RootLocationHasCredentials { get; } = Error.Validation(
        "library.rootLocationHasCredentials",
        "A root location must not contain a user name or password. Credentials are stored separately.");

    /// <summary>Gets the error for a media type that is not one of the defined values.</summary>
    public static Error MediaTypeInvalid { get; } = Error.Validation(
        "library.mediaTypeInvalid",
        "The media type of a library is Video, Music, Audiobook, Podcast, Ebook, or Comic.");

    /// <summary>Gets the error for a library content that is unknown, or given to a library that is not a video library.</summary>
    public static Error ContentInvalid { get; } = Error.Validation(
        "library.contentInvalid",
        "Video library content must be films, series, or home videos; other media types do not use video content.");

    /// <summary>Gets the error for a video library that has no content selection.</summary>
    public static Error ContentRequired { get; } = Error.Validation(
        "library.contentRequired",
        "Choose whether this video library contains films, series, or home videos.");

    /// <summary>Gets the error for a home-video library without an owning account, or an owner on any other library.</summary>
    public static Error OwnerInvalid { get; } = Error.Validation(
        "library.ownerInvalid",
        "A home-video library belongs to one account; other libraries belong to none.");

    /// <summary>Gets the error for a change of content to or from home videos, which would expose or hide a library at once.</summary>
    public static Error ContentLocked { get; } = Error.Conflict(
        "library.contentLocked",
        "A library cannot become a home-video library or stop being one. Create a new library instead.");

    /// <summary>
    /// Gets the error for a root that is the same folder as a root of a home-video library in another library, or lies
    /// inside or around one: the other library would scan the private files and show them to everyone it is visible to.
    /// </summary>
    public static Error RootPrivate { get; } = Error.Conflict(
        "library.rootPrivate",
        "This folder belongs to a home-video library, or a home-video library's folder lies inside it. Home videos never share their folders with another library.");

    /// <summary>Gets the error for a share with more accounts than <c>SetLibrarySharesHandler.MaxShares</c>.</summary>
    public static Error TooManyShares { get; } = Error.Validation(
        "library.tooManyShares",
        "A library is shared with at most 1000 accounts.");

    /// <summary>Gets the error for a share with an account that does not exist.</summary>
    public static Error ShareAccountNotFound { get; } = Error.Validation(
        "library.shareAccountNotFound",
        "One of the accounts to share with does not exist.");

    /// <summary>Creates the error for a media type that no enabled plugin handles.</summary>
    /// <param name="mediaType">The media type of the new library.</param>
    /// <returns>An <see cref="ErrorKind.Unprocessable"/> error.</returns>
    public static Error MediaTypeUnavailable(MediaType mediaType) => Error.Unprocessable(
        "library.mediaTypeUnavailable",
        $"No enabled plugin handles {mediaType} libraries. Enable one and restart the server.");

    /// <summary>Creates the error for the removal of a root whose storage cannot be reached.</summary>
    /// <param name="location">The location of the root.</param>
    /// <returns>A <see cref="ErrorKind.Conflict"/> error.</returns>
    public static Error RootOffline(string location) => Error.Conflict(
        "library.rootOffline",
        $"The root '{location}' cannot be reached, so it cannot be removed: an unreachable root is not an empty one. Bring it back online first.");

    /// <summary>Creates the error for the removal of roots with items that the caller has not confirmed.</summary>
    /// <param name="itemsToRemove">How many items the removal would delete, with their watch history.</param>
    /// <returns>A <see cref="ErrorKind.Conflict"/> error that carries the count as <c>itemsToRemove</c>.</returns>
    public static Error RootRemovalUnconfirmed(long itemsToRemove) => Error.Conflict(
        "library.rootRemovalUnconfirmed",
        $"Removing the roots would delete {itemsToRemove} items with their watch history. Send confirmItemRemoval to go ahead.",
        new Dictionary<string, object> { ["itemsToRemove"] = itemsToRemove });

    /// <summary>Creates the error for a library that does not exist.</summary>
    /// <param name="libraryId">The identifier that was asked for.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotFound(Guid libraryId) => Error.NotFound(
        "library.notFound",
        $"No library exists with ID '{libraryId}'.");

    /// <summary>Creates the error for a root location that does not have the form of its kind.</summary>
    /// <param name="kind">The kind of the root.</param>
    /// <returns>A <see cref="ErrorKind.Validation"/> error that names the expected form.</returns>
    public static Error RootLocationInvalid(StorageKind kind) => Error.Validation(
        "library.rootLocationInvalid",
        kind == StorageKind.Smb
            ? "An SMB root location has the form smb://host/share/path, without '..' segments."
            : "A local root location is an absolute path without '..' segments.");
}
