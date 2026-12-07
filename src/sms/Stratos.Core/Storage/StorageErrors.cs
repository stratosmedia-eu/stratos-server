// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Storage;

/// <summary>The errors of the storage providers. Codes start with <c>storage.</c>.</summary>
public static class StorageErrors
{
    /// <summary>The code of <see cref="Offline(string)"/>. Compare with this, because the message varies.</summary>
    public const string OfflineCode = "storage.offline";

    /// <summary>The code of <see cref="SpaceUnavailable(string)"/>. Compare with this, because the message varies.</summary>
    public const string SpaceUnavailableCode = "storage.spaceUnavailable";

    /// <summary>Gets the error for a path at which nothing exists, below a root that can be reached.</summary>
    public static Error NotFound { get; } = Error.NotFound(
        "storage.notFound",
        "No file or folder exists at this path.");

    /// <summary>Gets the error for a path that is not relative to the root in the form of <see cref="StoragePath"/>.</summary>
    public static Error PathInvalid { get; } = Error.Validation(
        "storage.pathInvalid",
        "A path inside a root is relative, uses '/' between folders, and has no '.', '..', or empty parts.");

    /// <summary>Gets the error for listing a path that is a file.</summary>
    public static Error NotADirectory { get; } = Error.Validation(
        "storage.notADirectory",
        "This path is a file, not a folder.");

    /// <summary>Gets the error for opening a path that is a directory.</summary>
    public static Error NotAFile { get; } = Error.Validation(
        "storage.notAFile",
        "This path is a folder, not a file.");

    /// <summary>Gets the error for a path the server's own account may not read. The person using the API cannot fix it.</summary>
    public static Error AccessDenied { get; } = Error.Unexpected(
        "storage.accessDenied",
        "The server is not allowed to read this path.");

    /// <summary>Gets the error for writing a file that is already there, without asking to replace it.</summary>
    public static Error AlreadyExists { get; } = Error.Conflict(
        "storage.alreadyExists",
        "A file with this name is already there.");

    /// <summary>
    /// Gets the error for a path the server may not write: a read-only share or mount, or an account without permission. The
    /// admin can change it on the storage.
    /// </summary>
    public static Error NotWritable { get; } = Error.Unexpected(
        "storage.notWritable",
        "The server is not allowed to write here: the share or folder is read-only, or the server's account has no permission.");

    /// <summary>
    /// Gets the error for a file that another program holds open (a sharing violation, a Windows lock). It passes: unlike
    /// <see cref="NotWritable"/> it says nothing about the permissions, so the same write can be tried again later.
    /// </summary>
    public static Error InUse { get; } = Error.Conflict(
        "storage.inUse",
        "Another program is using this file at the moment. Try again later.");

    /// <summary>Gets the error for a root the system refuses to watch for changes (LIB-04); the root is then scanned on a schedule.</summary>
    /// <param name="reason">Why, for the log.</param>
    /// <returns>The error.</returns>
    public static Error WatchUnavailable(string reason) => Error.Unexpected("storage.watchUnavailable", $"The location cannot be watched for changes. {reason}");

    /// <summary>
    /// Gets the error for a folder the server admin chose in the folder picker that the server's own account may not
    /// read. Unlike <see cref="AccessDenied"/> it is an answer the admin can act on (pick another folder, or change the
    /// folder's permissions), so it is a 403.
    /// </summary>
    public static Error FolderAccessDenied { get; } = Error.Forbidden(
        "storage.folderAccessDenied",
        "The server's account is not allowed to read this folder.");

    /// <summary>Gets the error for credentials that are not well-formed: a password without a user name, or a value that is too long.</summary>
    public static Error CredentialsInvalid { get; } = Error.Validation(
        "storage.credentialsInvalid",
        $"Credentials need a user name, and no value may be longer than {StorageCredentials.MaxLength} characters.");

    /// <summary>
    /// Gets the error for a share that does not let the server in: the user name or password is wrong, or
    /// the root has no credentials and the share does not allow guests. Like <see cref="Offline(string)"/>,
    /// it says nothing about the files.
    /// </summary>
    public static Error CredentialsRejected { get; } = Error.Unexpected(
        "storage.credentialsRejected",
        "The share did not accept the user name and password, or it does not allow guest access.");

    /// <summary>
    /// Creates the error for a root that cannot be reached: the folder is not mounted, the host does not
    /// answer, the share is gone (DECISIONS.md D-11). It never means that the root is empty.
    /// </summary>
    /// <param name="reason">
    /// What the provider found, as one sentence for the server admin. It names no host, user, or password.
    /// </param>
    /// <returns>An error with the code <see cref="OfflineCode"/>.</returns>
    /// <remarks>
    /// The kind is <see cref="ErrorKind.Unexpected"/> until an endpoint needs to answer it with its own
    /// status code.
    /// </remarks>
    public static Error Offline(string reason) => Error.Unexpected(OfflineCode, $"The storage cannot be reached. {reason}");

    /// <summary>The storage cannot say how much space a root has (LIB-10); the places list shows "n/a".</summary>
    /// <param name="reason">Why, in a short sentence.</param>
    /// <returns>The error.</returns>
    public static Error SpaceUnavailable(string reason) => Error.Unexpected(SpaceUnavailableCode, $"The space of the storage is not known. {reason}");

    /// <summary>
    /// Tells whether an error says that the root as a whole cannot be read right now, so that nothing is
    /// known about its files. A scan must not treat such a root as empty.
    /// </summary>
    /// <param name="error">The error of a storage provider.</param>
    /// <returns><c>true</c> for an <see cref="Offline(string)"/> error and for <see cref="CredentialsRejected"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="error"/> is <c>null</c>.</exception>
    public static bool IsOffline(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Code == OfflineCode || error == CredentialsRejected;
    }
}
