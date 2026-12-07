// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Stratos.Core.Results;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Store;

namespace Stratos.Core.Store;

/// <summary>
/// Checks a downloaded package against its catalog entry before anything of it is used (ORB-01): the archive's SHA-256
/// and size, then its manifest, then every file's size and SHA-256, with nothing missing and nothing extra.
/// </summary>
/// <remarks>
/// <para>
/// The catalog's signature covers the archive's SHA-256, and the archive covers the manifest, so a package that passes
/// is exactly what the store signed. Sizes are checked while reading, so an archive that lies about its sizes (a ZIP
/// bomb) stops at the declared size. Entries for folders (a name ending in <c>/</c>, no content) are allowed and ignored;
/// links, devices and other special entries are refused.
/// </para>
/// <para>
/// <b>Contract for the installer (ORB-02).</b> The check holds only for the bytes it read: keep the downloaded file in a
/// private folder, open with <see cref="FileShare.None"/> from download to the end of unpacking, hash each file again
/// while unpacking into a staging folder, write every file with an explicit mode, check that each target path stays
/// under the staging folder, and move the folder into place only at the end.
/// </para>
/// </remarks>
public static class PackageVerifier
{
    /// <summary>The name of the manifest at the archive's root.</summary>
    public const string ManifestName = "stratos-package.json";

    /// <summary>The largest manifest, in bytes.</summary>
    public const int MaxManifestBytes = 1024 * 1024;

    /// <summary>The most files one package may hold.</summary>
    public const int MaxFiles = 5_000;

    /// <summary>The largest package, unpacked, in bytes.</summary>
    public const long MaxUnpackedBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>The format version this server reads.</summary>
    public const int FormatVersion = 1;

    /// <summary>Checks a package archive.</summary>
    /// <param name="archive">The archive as downloaded; readable and seekable.</param>
    /// <param name="entry">The catalog entry it was downloaded for (from a verified catalog).</param>
    /// <param name="cancellationToken">Token to cancel the check.</param>
    /// <returns>
    /// The manifest, or <see cref="StoreErrors.PackageTampered"/> when a hash, a size, or the identity differs from what
    /// was signed, or <see cref="StoreErrors.PackageInvalid"/> when the archive breaks the format.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="archive"/> is not readable and seekable.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static async Task<Result<PackageManifestDto>> VerifyAsync(Stream archive, CatalogEntryDto entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(entry);
        if (!archive.CanRead || !archive.CanSeek)
        {
            throw new ArgumentException("The archive must be readable and seekable.", nameof(archive));
        }

        archive.Position = 0;
        if (archive.Length != entry.Size
            || Convert.ToHexStringLower(await SHA256.HashDataAsync(archive, cancellationToken).ConfigureAwait(false)) != entry.Sha256)
        {
            return StoreErrors.PackageTampered;
        }

        archive.Position = 0;
        try
        {
            await using var zip = await ZipArchive.CreateAsync(archive, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken).ConfigureAwait(false);
            return await VerifyContentAsync(zip, entry, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            return StoreErrors.PackageInvalid;
        }
    }

    /// <summary>Picks the files of a verified package that a platform installs: those for every platform and those for its runtime.</summary>
    /// <param name="manifest">The verified manifest.</param>
    /// <param name="rid">The platform's runtime identifier, for example <c>linux-x64</c>.</param>
    /// <returns>The files to unpack.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="manifest"/> is <c>null</c>.</exception>
    public static IReadOnlyList<PackageFileDto> FilesFor(PackageManifestDto manifest, string rid)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return [.. manifest.Files.Where(file => file.Rid is null || string.Equals(file.Rid, rid, StringComparison.Ordinal))];
    }

    private static async Task<Result<PackageManifestDto>> VerifyContentAsync(ZipArchive zip, CatalogEntryDto entry, CancellationToken cancellationToken)
    {
        if (zip.Entries.Count > (2 * MaxFiles) + 1 || zip.Entries.Any(each => !IsRegularOrFolder(each)))
        {
            return StoreErrors.PackageInvalid;
        }

        var entries = zip.Entries.Where(each => !IsFolder(each)).ToArray();
        if (entries.Length > MaxFiles + 1
            || entries.Any(each => each.FullName != ManifestName && !PackageRules.IsSafePath(each.FullName))
            || entries.Select(each => PackageRules.FoldedPath(each.FullName)).Distinct(StringComparer.Ordinal).Count() != entries.Length
            || zip.GetEntry(ManifestName) is not { } manifestEntry)
        {
            return StoreErrors.PackageInvalid;
        }

        var manifestBytes = await ReadBoundedAsync(manifestEntry, MaxManifestBytes, cancellationToken).ConfigureAwait(false);
        PackageManifestDto? manifest;
        try
        {
            manifest = manifestBytes is null ? null : JsonSerializer.Deserialize<PackageManifestDto>(manifestBytes, StratosJson.Options);
        }
        catch (JsonException)
        {
            return StoreErrors.PackageInvalid;
        }

        if (manifest is null || !IsValid(manifest))
        {
            return StoreErrors.PackageInvalid;
        }

        if (manifest.Id != entry.Id || manifest.Kind != entry.Kind || manifest.Version != entry.Version || manifest.MinServerVersion != entry.MinServerVersion
            || manifest.Name != entry.Name)
        {
            return StoreErrors.PackageTampered;
        }

        var declared = manifest.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
        if (entries.Length != declared.Count + 1 || entries.Any(each => each.FullName != ManifestName && !declared.ContainsKey(each.FullName)))
        {
            return StoreErrors.PackageTampered;
        }

        foreach (var zipEntry in entries.Where(each => each.FullName != ManifestName))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = declared[zipEntry.FullName];
            if (zipEntry.Length != file.Size || !await MatchesAsync(zipEntry, file, cancellationToken).ConfigureAwait(false))
            {
                return StoreErrors.PackageTampered;
            }
        }

        return manifest;
    }

    private static bool IsValid(PackageManifestDto manifest) =>
        manifest.FormatVersion == FormatVersion
        && Enum.IsDefined(manifest.Kind)
        && PackageRules.AreValid(manifest.Id, manifest.Name, manifest.Version, manifest.MinServerVersion)
        && PackageRules.IsContact(manifest.MaintainerContact)
        && manifest.Licenses is { Count: > 0 } && manifest.Licenses.All(license => license is { Length: > 0 and <= 100 })
        && manifest.Permissions is not null && manifest.Permissions.All(permission => permission is not null && Plugin.Abstractions.PluginDescriptor.IsValidId(permission.Name)
            && PackageRules.IsDisplayText(permission.Description, 200))
        && manifest.Files is { Count: <= MaxFiles }
        && manifest.Files.All(file => file is not null && PackageRules.IsSafePath(file.Path) && file.Path != ManifestName
            && file.Size is >= 0 and <= MaxUnpackedBytes
            && PackageRules.IsSha256(file.Sha256) && (file.Rid is null || PackageRules.IsRid(file.Rid)))
        && HasDistinctFilesAndFolders(manifest.Files)
        && manifest.Files.Sum(file => file.Size) <= MaxUnpackedBytes;

    // One file per path on every file system (case and Unicode form folded), and no file that is also a folder of another.
    private static bool HasDistinctFilesAndFolders(IReadOnlyList<PackageFileDto> files)
    {
        var folded = files.Select(file => PackageRules.FoldedPath(file.Path)).ToArray();
        var paths = folded.ToHashSet(StringComparer.Ordinal);
        if (paths.Count != files.Count)
        {
            return false;
        }

        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parts in folded.Select(path => path.Split('/')))
        {
            for (var depth = 1; depth < parts.Length; depth++)
            {
                folders.Add(string.Join('/', parts[..depth]));
            }
        }

        return !paths.Overlaps(folders) && !folders.Contains(PackageRules.FoldedPath(ManifestName));
    }

    // Unix file types in the upper half of the external attributes; 0 means none was written (Windows tools).
    private const int UnixTypeMask = 0xF000;
    private const int UnixRegularFile = 0x8000;
    private const int UnixFolder = 0x4000;

    private static int UnixType(ZipArchiveEntry entry) => (entry.ExternalAttributes >> 16) & UnixTypeMask;

    private static bool IsFolder(ZipArchiveEntry entry) =>
        entry.FullName.EndsWith('/') && entry.Length == 0 && UnixType(entry) is 0 or UnixFolder;

    private static bool IsRegularOrFolder(ZipArchiveEntry entry) =>
        IsFolder(entry) || (!entry.FullName.EndsWith('/') && UnixType(entry) is 0 or UnixRegularFile);

    private static async Task<bool> MatchesAsync(ZipArchiveEntry zipEntry, PackageFileDto file, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        await using var content = await zipEntry.OpenAsync(cancellationToken).ConfigureAwait(false);
        int read;
        while ((read = await content.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > file.Size)
            {
                return false;
            }

            hash.AppendData(buffer, 0, read);
        }

        return total == file.Size && Convert.ToHexStringLower(hash.GetHashAndReset()) == file.Sha256;
    }

    private static async Task<byte[]?> ReadBoundedAsync(ZipArchiveEntry zipEntry, int limit, CancellationToken cancellationToken)
    {
        if (zipEntry.Length > limit)
        {
            return null;
        }

        await using var content = await zipEntry.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var copy = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while ((read = await content.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (copy.Length + read > limit)
            {
                return null;
            }

            copy.Write(buffer, 0, read);
        }

        return copy.ToArray();
    }
}
