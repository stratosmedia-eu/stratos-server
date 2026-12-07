// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stratos.Core.Store;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Store;

namespace Stratos.Core.Tests.Store;

/// <summary>
/// Tests the package check (ORB-01): an archive passes only when it is byte for byte what the catalog signed and every
/// file is what its manifest says; anything else is rejected before a byte of it is used.
/// </summary>
public sealed class PackageVerifierTests
{
    private static readonly byte[] _common = Encoding.UTF8.GetBytes("common assembly");
    private static readonly byte[] _linux = Encoding.UTF8.GetBytes("linux native library");
    private static readonly byte[] _windows = Encoding.UTF8.GetBytes("windows native library");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an untouched package passes with its manifest, and that each platform gets its own files.</summary>
    [Fact]
    public async Task VerifyAsync_UntouchedPackage_ReturnsTheManifest()
    {
        // Arrange
        var (archive, entry) = Build(Manifest(), Files());

        // Act
        var verified = await PackageVerifier.VerifyAsync(archive, entry, Cancel);

        // Assert
        verified.IsSuccess.Should().BeTrue();
        PackageVerifier.FilesFor(verified.Value, "linux-x64").Select(file => file.Path).Should().Equal("lib/acme.dll", "runtimes/linux-x64/libacme.so");
        PackageVerifier.FilesFor(verified.Value, "win-x64").Select(file => file.Path).Should().Equal("lib/acme.dll", "runtimes/win-x64/acme.dll");
    }

    /// <summary>Verifies each way a package can differ from what was signed.</summary>
    /// <param name="scenario">What was changed.</param>
    [Theory]
    [InlineData("archiveByteFlipped")]
    [InlineData("archiveSizeDiffers")]
    [InlineData("fileChangedManifestNot")]
    [InlineData("extraFile")]
    [InlineData("missingFile")]
    [InlineData("otherPackageId")]
    [InlineData("otherVersion")]
    [InlineData("declaredSizeTooSmall")]
    [InlineData("otherName")]
    public async Task VerifyAsync_Tampered_IsRejected(string scenario)
    {
        // Arrange
        var files = Files();
        var manifest = Manifest();
        switch (scenario)
        {
            case "fileChangedManifestNot": files["lib/acme.dll"] = Encoding.UTF8.GetBytes("evil assembly!!"); break;
            case "extraFile": files["lib/extra.dll"] = _common; break;
            case "missingFile": files.Remove("runtimes/win-x64/acme.dll"); break;
            case "otherPackageId": manifest = manifest with { Id = "acme_other" }; break;
            case "otherVersion": manifest = manifest with { Version = "2.1.1" }; break;
            case "otherName": manifest = manifest with { Name = "Acme subtitles PRO" }; break;
            case "declaredSizeTooSmall":
                manifest = manifest with { Files = [.. manifest.Files.Select(file => file.Path == "lib/acme.dll" ? file with { Size = 3 } : file)] };
                break;
        }

        var (archive, entry) = Build(manifest, files);
        if (scenario is "otherPackageId" or "otherVersion" or "otherName")
        {
            entry = entry with { Id = "acme_subtitles", Version = "2.1.0", Name = "Acme subtitles" };
        }

        if (scenario == "archiveByteFlipped")
        {
            var bytes = archive.ToArray();
            bytes[^30] ^= 0xFF;
            archive = new MemoryStream(bytes);
        }

        if (scenario == "archiveSizeDiffers")
        {
            entry = entry with { Size = entry.Size + 1 };
        }

        // Act
        var verified = await PackageVerifier.VerifyAsync(archive, entry, Cancel);

        // Assert
        verified.Error.Should().Be(StoreErrors.PackageTampered);
    }

    /// <summary>Verifies that an archive breaking the format is rejected: no manifest, a path that leaves the folder, not a ZIP.</summary>
    /// <param name="scenario">What is wrong.</param>
    [Theory]
    [InlineData("noManifest")]
    [InlineData("pathLeavesTheFolder")]
    [InlineData("absolutePath")]
    [InlineData("notAZip")]
    [InlineData("manifestNotJson")]
    [InlineData("unsafeRid")]
    [InlineData("caseCollision")]
    [InlineData("unicodeCollision")]
    [InlineData("dotSpaceSegment")]
    [InlineData("trailingDot")]
    [InlineData("deviceName")]
    [InlineData("fileIsAlsoAFolder")]
    [InlineData("sizesOverflow")]
    [InlineData("symbolicLink")]
    public async Task VerifyAsync_InvalidFormat_IsRejected(string scenario)
    {
        // Arrange
        var files = Files();
        var manifest = Manifest();
        MemoryStream archive;
        CatalogEntryDto entry;
        switch (scenario)
        {
            case "noManifest":
                (archive, entry) = Build(null, files);
                break;
            case "pathLeavesTheFolder":
                files["../evil.so"] = _linux;
                (archive, entry) = Build(manifest with { Files = [.. manifest.Files, File("../evil.so", _linux)] }, files);
                break;
            case "absolutePath":
                files["/etc/evil"] = _linux;
                (archive, entry) = Build(manifest with { Files = [.. manifest.Files, File("/etc/evil", _linux)] }, files);
                break;
            case "notAZip":
                archive = new MemoryStream(Encoding.UTF8.GetBytes("plain text, not an archive"));
                entry = Entry(archive);
                break;
            case "manifestNotJson":
                files[PackageVerifier.ManifestName] = Encoding.UTF8.GetBytes("{ not json");
                (archive, entry) = Build(null, files);
                break;
            case "unsafeRid":
                (archive, entry) = Build(manifest with { Files = [.. manifest.Files.Select(file => file.Rid is null ? file : file with { Rid = "../x" })] }, files);
                break;
            case "caseCollision":
                (archive, entry) = WithExtra(manifest, files, "lib/ACME.dll");
                break;
            case "unicodeCollision":
                (archive, entry) = BuildWith(manifest, files, ("lib/caf\u00E9.txt", _common), ("lib/cafe\u0301.txt", _common));
                break;
            case "dotSpaceSegment":
                (archive, entry) = WithExtra(manifest, files, ".. /evil.so");
                break;
            case "trailingDot":
                (archive, entry) = WithExtra(manifest, files, "lib/evil.dll.");
                break;
            case "deviceName":
                (archive, entry) = WithExtra(manifest, files, "lib/nul.txt");
                break;
            case "fileIsAlsoAFolder":
                (archive, entry) = WithExtra(manifest, files, "lib/acme.dll/inner.dll");
                break;
            case "sizesOverflow":
                (archive, entry) = Build(manifest with { Files = [.. manifest.Files.Select(file => file with { Size = long.MaxValue })] }, files);
                break;
            default:
                (archive, entry) = Build(manifest, files, symbolicLink: "lib/acme.dll");
                break;
        }

        // Act
        var verified = await PackageVerifier.VerifyAsync(archive, entry, Cancel);

        // Assert
        verified.Error.Should().Be(StoreErrors.PackageInvalid);
    }

    /// <summary>Verifies that folder entries, which <c>zip -r</c> writes, are accepted and ignored.</summary>
    [Fact]
    public async Task VerifyAsync_WithFolderEntries_Passes()
    {
        // Arrange
        var (archive, entry) = Build(Manifest(), Files(), folders: ["lib/", "runtimes/", "runtimes/linux-x64/"]);

        // Act
        var verified = await PackageVerifier.VerifyAsync(archive, entry, Cancel);

        // Assert
        verified.IsSuccess.Should().BeTrue();
    }

    private static (MemoryStream Archive, CatalogEntryDto Entry) WithExtra(PackageManifestDto manifest, Dictionary<string, byte[]> files, string path) =>
        BuildWith(manifest, files, (path, _linux));

    private static (MemoryStream Archive, CatalogEntryDto Entry) BuildWith(PackageManifestDto manifest, Dictionary<string, byte[]> files, params (string Path, byte[] Content)[] extra)
    {
        foreach (var (path, content) in extra)
        {
            files[path] = content;
        }

        return Build(manifest with { Files = [.. manifest.Files, .. extra.Select(each => File(each.Path, each.Content))] }, files);
    }

    private static Dictionary<string, byte[]> Files() => new(StringComparer.Ordinal)
    {
        ["lib/acme.dll"] = _common,
        ["runtimes/linux-x64/libacme.so"] = _linux,
        ["runtimes/win-x64/acme.dll"] = _windows,
    };

    private static PackageManifestDto Manifest() => new(
        1,
        "acme_subtitles",
        PackageKind.Plugin,
        "Acme subtitles",
        "2.1.0",
        "1.0.0",
        "plugins@acme.example",
        ["MIT"],
        [new PackagePermissionDto("network", "Downloads subtitles from acme.example.")],
        [File("lib/acme.dll", _common), File("runtimes/linux-x64/libacme.so", _linux, "linux-x64"), File("runtimes/win-x64/acme.dll", _windows, "win-x64")]);

    private static PackageFileDto File(string path, byte[] content, string? rid = null) =>
        new(path, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), rid);

    // Writes the archive (manifest first, then the files) and the catalog entry a store would sign for it.
    private static (MemoryStream Archive, CatalogEntryDto Entry) Build(
        PackageManifestDto? manifest, Dictionary<string, byte[]> files, string? symbolicLink = null, string[]? folders = null)
    {
        var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var folder in folders ?? [])
            {
                zip.CreateEntry(folder).ExternalAttributes = 0x41ED << 16;
            }

            if (manifest is not null)
            {
                _ = Write(zip, PackageVerifier.ManifestName, JsonSerializer.SerializeToUtf8Bytes(manifest, StratosJson.Options));
            }

            foreach (var (path, content) in files)
            {
                var written = Write(zip, path, content);
                if (path == symbolicLink)
                {
                    written.ExternalAttributes = 0xA1FF << 16;
                }
            }
        }

        var entry = Entry(archive) with { Id = manifest?.Id ?? "acme_subtitles", Version = manifest?.Version ?? "2.1.0", Name = manifest?.Name ?? "Acme subtitles" };
        return (archive, entry);
    }

    private static ZipArchiveEntry Write(ZipArchive zip, string path, byte[] content)
    {
        var entry = zip.CreateEntry(path);
        using (var stream = entry.Open())
        {
            stream.Write(content);
        }

        return entry;
    }

    private static CatalogEntryDto Entry(MemoryStream archive) => new(
        "acme_subtitles",
        PackageKind.Plugin,
        "Acme subtitles",
        "2.1.0",
        "1.0.0",
        "packages/acme_subtitles-2.1.0.zip",
        archive.Length,
        Convert.ToHexStringLower(SHA256.HashData(archive.ToArray())));
}
