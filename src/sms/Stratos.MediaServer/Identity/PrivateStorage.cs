// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Identity;

/// <summary>
/// Creates the directories and files that hold secrets so that only the account running the server can
/// reach them.
/// </summary>
/// <remarks>
/// On Linux and macOS that is the permission mode (0700 for a directory, 0600 for a file). On Windows a
/// directory inherits the access list of the data directory, which the installation has to restrict.
/// </remarks>
internal static partial class PrivateStorage
{
    private const UnixFileMode DirectoryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Creates a directory for the owner only, or takes group and world access away from an existing one.</summary>
    /// <param name="path">The directory.</param>
    /// <param name="logger">Receives a warning when an existing directory cannot be restricted.</param>
    public static void EnsureDirectory(string path, ILogger logger)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }

        if (!Directory.Exists(path))
        {
            Directory.CreateDirectory(path, DirectoryMode);
            return;
        }

        Restrict(path, DirectoryMode, logger);
    }

    /// <summary>Takes group and world access away from an existing file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="logger">Receives a warning when the file cannot be restricted.</param>
    public static void RestrictFile(string path, ILogger logger)
    {
        if (!OperatingSystem.IsWindows())
        {
            Restrict(path, FileMode, logger);
        }
    }

    /// <summary>Writes a new file for the owner only. The file appears under its name only once it is complete.</summary>
    /// <param name="path">The file to create.</param>
    /// <param name="content">The content of the file.</param>
    /// <exception cref="IOException">Thrown when the file already exists or cannot be written.</exception>
    public static void WriteNewFile(string path, ReadOnlySpan<byte> content) => Write(path, content, overwrite: false);

    /// <summary>Replaces a file for the owner only. Readers see the old content or the new one, never a partial file.</summary>
    /// <param name="path">The file to create or replace.</param>
    /// <param name="content">The new content of the file.</param>
    /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
    public static void ReplaceFile(string path, ReadOnlySpan<byte> content) => Write(path, content, overwrite: true);

    private static void Write(string path, ReadOnlySpan<byte> content, bool overwrite)
    {
        var temporary = path + ".tmp";
        File.Delete(temporary);

        var options = new FileStreamOptions
        {
            Mode = System.IO.FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = FileMode;
        }

        using (var stream = new FileStream(temporary, options))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, overwrite);
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void Restrict(string path, UnixFileMode mode, ILogger logger)
    {
        try
        {
            if (File.GetUnixFileMode(path) != mode)
            {
                File.SetUnixFileMode(path, mode);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Some file systems (SMB and FAT mounts) have no permission modes. The server still runs;
            // the person operating it has to know that the secrets are only as private as the mount.
            LogNotRestricted(logger, exception, path);
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Could not restrict '{Path}' to the account running the server. Make sure no other account can read it.")]
    private static partial void LogNotRestricted(ILogger logger, Exception exception, string path);
}
