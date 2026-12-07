// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Stratos.Core.Results;
using Stratos.Database.Sqlite;
using Stratos.MediaServer.Identity;

namespace Stratos.MediaServer.Backup;

/// <summary>
/// Creates and restores the backup of one server (ADM-03): the SQLite database as a consistent snapshot, plus the data
/// directory's files that make the server what it is (identity key, key ring, stored share credentials, settings files),
/// in one zip that is sealed by <see cref="BackupArchive"/>. Cache, logs and earlier backups are left out.
/// </summary>
/// <remarks>
/// A restore only goes onto a fresh install: it refuses a data directory that already holds an identity or a database, so a
/// wrong directory is never overwritten. PostgreSQL is not covered yet (<see cref="BackupErrors.ProviderNotSupported"/>).
/// </remarks>
internal static class ServerBackup
{
    /// <summary>The folder below the data directory where backups go by default; it is never part of a backup.</summary>
    public const string FolderName = "backups";

    private const string ManifestName = "manifest.json";
    private const string DatabaseEntry = "database/stratos.db";
    private const string FilesPrefix = "data/";
    private const int Format = 1;
    private static readonly string[] _skippedTopFolders = [FolderName, "cache", "logs", SqliteDatabase.FolderName];

    /// <summary>Writes an encrypted backup.</summary>
    /// <param name="dataDir">The server's data directory.</param>
    /// <param name="databaseFile">The SQLite database file.</param>
    /// <param name="outputPath">Where the backup goes; an existing file is replaced.</param>
    /// <param name="passphrase">The passphrase that seals it.</param>
    /// <param name="now">The time to record in the manifest.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes with a failure for a weak passphrase.</returns>
    public static async Task<Result> CreateAsync(string dataDir, string databaseFile, string outputPath, string passphrase, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(passphrase) || passphrase.Length < BackupArchive.MinPassphraseLength)
        {
            return Result.Failure(BackupErrors.PassphraseWeak);
        }

        var work = CreateWorkDirectory(dataDir, "backup");
        try
        {
            var snapshot = Path.Combine(work, "stratos.db");
            await SqliteDatabase.SnapshotFileAsync(databaseFile, snapshot, cancellationToken).ConfigureAwait(false);

            var zipPath = Path.Combine(work, "backup.zip");
            await using (var zipStream = new FileStream(zipPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, useAsync: true))
            using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Create))
            {
                var manifest = JsonSerializer.Serialize(new { format = Format, createdAt = now.ToString("O", CultureInfo.InvariantCulture), database = "sqlite" });
                var entry = zip.CreateEntry(ManifestName);
                await using (var writer = entry.Open())
                {
                    await writer.WriteAsync(System.Text.Encoding.UTF8.GetBytes(manifest), cancellationToken).ConfigureAwait(false);
                }

                zip.CreateEntryFromFile(snapshot, DatabaseEntry, CompressionLevel.Fastest);
                foreach (var file in DataFiles(dataDir))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    zip.CreateEntryFromFile(file, FilesPrefix + Path.GetRelativePath(dataDir, file).Replace('\\', '/'), CompressionLevel.Fastest);
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
            await using var input = File.OpenRead(zipPath);
            await using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            var sealedResult = await BackupArchive.EncryptAsync(input, output, passphrase, cancellationToken).ConfigureAwait(false);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(outputPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            return sealedResult;
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    /// <summary>Restores a backup onto a fresh data directory.</summary>
    /// <param name="backupPath">The backup file.</param>
    /// <param name="dataDir">The data directory to fill.</param>
    /// <param name="databaseFile">Where the SQLite database file goes.</param>
    /// <param name="passphrase">The passphrase it was sealed with.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes with a failure for a wrong passphrase, a damaged file, or a directory that is not fresh.</returns>
    public static async Task<Result> RestoreAsync(string backupPath, string dataDir, string databaseFile, string passphrase, CancellationToken cancellationToken = default)
    {
        if (File.Exists(Path.Combine(dataDir, ServerIdentity.DirectoryName, ServerIdentity.KeyFileName)) || File.Exists(databaseFile))
        {
            return Result.Failure(BackupErrors.TargetNotEmpty);
        }

        var work = CreateWorkDirectory(dataDir, "restore");
        try
        {
            var zipPath = Path.Combine(work, "backup.zip");
            await using (var input = File.OpenRead(backupPath))
            await using (var plain = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var opened = await BackupArchive.DecryptAsync(input, plain, passphrase, cancellationToken).ConfigureAwait(false);
                if (opened.IsFailure)
                {
                    return opened;
                }
            }

            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.GetEntry(ManifestName) is null || zip.GetEntry(DatabaseEntry) is null)
            {
                return Result.Failure(BackupErrors.Malformed);
            }

            // Check every path first, so a bad entry stops the restore before anything is written.
            var root = Path.GetFullPath(dataDir) + Path.DirectorySeparatorChar;
            var files = zip.Entries.Where(entry => entry.FullName.StartsWith(FilesPrefix, StringComparison.Ordinal) && entry.Name.Length > 0).ToArray();
            foreach (var entry in files)
            {
                if (!Path.GetFullPath(Path.Combine(dataDir, entry.FullName[FilesPrefix.Length..])).StartsWith(root, StringComparison.Ordinal))
                {
                    return Result.Failure(BackupErrors.Malformed);
                }
            }

            foreach (var entry in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var target = Path.GetFullPath(Path.Combine(dataDir, entry.FullName[FilesPrefix.Length..]));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: false);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databaseFile))!);
            zip.GetEntry(DatabaseEntry)!.ExtractToFile(databaseFile, overwrite: false);
            return Result.Success();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // The unsealed zip holds the identity key, the key ring and the database, so it never goes to the shared temp folder:
    // it stays below the data directory (whose backups folder no backup includes), in a folder only the server's user can read.
    private static string CreateWorkDirectory(string dataDir, string purpose)
    {
        var work = Path.Combine(dataDir, FolderName, $".{purpose}-{Guid.CreateVersion7():N}");
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(work);
        }
        else
        {
            Directory.CreateDirectory(Path.Combine(dataDir, FolderName), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.CreateDirectory(work, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return work;
    }

    private static IEnumerable<string> DataFiles(string dataDir)
    {
        foreach (var file in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
        {
            var top = Path.GetRelativePath(dataDir, file).Split(Path.DirectorySeparatorChar)[0];
            if (!_skippedTopFolders.Contains(top, StringComparer.Ordinal))
            {
                yield return file;
            }
        }
    }
}
