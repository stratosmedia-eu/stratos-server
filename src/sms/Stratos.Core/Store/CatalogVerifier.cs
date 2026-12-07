// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Text.Json;
using Stratos.Core.Results;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Store;

namespace Stratos.Core.Store;

/// <summary>
/// Checks a store's signed catalog (ORB-01): a signature by a trusted key over the exact payload bytes, then the
/// payload's format and its validity period. Nothing in an unverified catalog is ever read.
/// </summary>
/// <param name="signatures">Checks Ed25519 signatures.</param>
/// <param name="time">The clock, for the validity period.</param>
public sealed class CatalogVerifier(ISignatureVerifier signatures, TimeProvider time)
{
    /// <summary>The largest payload accepted, in bytes.</summary>
    public const int MaxPayloadBytes = 8 * 1024 * 1024;

    /// <summary>The most package versions one catalog may list.</summary>
    public const int MaxPackages = 20_000;

    /// <summary>The most signatures one catalog may carry.</summary>
    public const int MaxSignatures = 8;

    /// <summary>How far a catalog's generation time may lie in the future (clocks differ).</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(10);

    /// <summary>The format version this server reads.</summary>
    public const int FormatVersion = 1;

    /// <summary>The longest a catalog may be valid (<c>expiresAt</c> less <c>generatedAt</c>), so a replay is always bounded.</summary>
    public static readonly TimeSpan MaxValidity = TimeSpan.FromDays(30);

    /// <summary>The largest package archive a catalog may list, in bytes.</summary>
    public const long MaxArchiveBytes = 1024L * 1024 * 1024;

    /// <summary>The JOSE name of Ed25519, the one signature algorithm a catalog may use today (<see cref="CatalogSignatureDto.Alg"/>).</summary>
    public const string Ed25519Alg = "EdDSA";

    /// <summary>
    /// What comes before the payload in the signed bytes: a signature over a catalog can never be taken for a signature
    /// over anything else the same key signs, and the other way round.
    /// </summary>
    public static ReadOnlySpan<byte> SigningContext => "stratos-orbit-catalog-v1\n"u8;

    /// <summary>Makes the bytes a store signs for a payload: <see cref="SigningContext"/>, then the payload.</summary>
    /// <param name="payload">The UTF-8 JSON of the index.</param>
    /// <returns>The bytes to sign.</returns>
    public static byte[] SignedBytes(ReadOnlySpan<byte> payload) => [.. SigningContext, .. payload];

    /// <summary>Checks a signed catalog against the keys the server trusts for that store.</summary>
    /// <param name="catalog">The catalog as the store published it.</param>
    /// <param name="trusted">The store's trusted keys (for the official store, <see cref="OfficialCatalogKeys.Pinned"/>).</param>
    /// <returns>
    /// The index, or <see cref="StoreErrors.CatalogSignatureInvalid"/> when no trusted key signed it or a signature by a
    /// trusted key fails, <see cref="StoreErrors.CatalogInvalid"/>, or <see cref="StoreErrors.CatalogExpired"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    public Result<CatalogIndexDto> Verify(SignedCatalogDto catalog, IReadOnlyCollection<CatalogKey> trusted)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(trusted);
        if (catalog.Payload is null || catalog.Signatures is null || catalog.Signatures.Count is 0 or > MaxSignatures
            || Base64Url.GetMaxDecodedLength(catalog.Payload.Length) > MaxPayloadBytes)
        {
            return StoreErrors.CatalogSignatureInvalid;
        }

        byte[] payload;
        try
        {
            payload = Base64Url.DecodeFromChars(catalog.Payload);
        }
        catch (FormatException)
        {
            return StoreErrors.CatalogSignatureInvalid;
        }

        var now = time.GetUtcNow();
        if (!IsSignedByTrustedKey(SignedBytes(payload), catalog.Signatures, [.. trusted.Where(key => key.NotAfter is null || key.NotAfter > now)]))
        {
            return StoreErrors.CatalogSignatureInvalid;
        }

        CatalogIndexDto? index;
        try
        {
            index = JsonSerializer.Deserialize<CatalogIndexDto>(payload, StratosJson.Options);
        }
        catch (JsonException)
        {
            return StoreErrors.CatalogInvalid;
        }

        if (index is null || index.FormatVersion != FormatVersion || index.Packages is null || index.Packages.Count > MaxPackages
            || index.Packages.Any(entry => !IsValid(entry))
            || index.Packages.Select(entry => (entry.Kind, entry.Id, entry.Version)).Distinct().Count() != index.Packages.Count
            || index.ExpiresAt <= index.GeneratedAt
            || index.ExpiresAt - index.GeneratedAt > MaxValidity)
        {
            return StoreErrors.CatalogInvalid;
        }

        return now >= index.ExpiresAt || index.GeneratedAt > now + ClockSkew ? StoreErrors.CatalogExpired : index;
    }

    // Every signature by a trusted key must hold, and at least one must exist: a failing signature under a trusted key
    // ID means the payload was changed, even if another signature holds. Signatures by unknown keys are ignored (another
    // server may trust a newer key during a key change).
    private bool IsSignedByTrustedKey(byte[] signed, IReadOnlyList<CatalogSignatureDto> list, IReadOnlyCollection<CatalogKey> trusted)
    {
        var verified = 0;
        foreach (var signature in list)
        {
            if (signature?.KeyId is null || signature.Signature is null)
            {
                return false;
            }

            // Every trusted key with this ID is tried: two keys whose 64-bit IDs collide must not shadow each other.
            var keys = trusted.Where(each => each.KeyId == signature.KeyId).ToArray();
            if (keys.Length == 0)
            {
                continue;
            }

            // A trusted key under an algorithm this server does not know is refused, never guessed (D-39, PQ-04).
            if (signature.Alg is not null && !string.Equals(signature.Alg, Ed25519Alg, StringComparison.Ordinal))
            {
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = Base64Url.DecodeFromChars(signature.Signature);
            }
            catch (FormatException)
            {
                return false;
            }

            if (!keys.Any(key => signatures.Verify([.. key.PublicKey], signed, bytes)))
            {
                return false;
            }

            verified++;
        }

        return verified > 0;
    }

    private static bool IsValid(CatalogEntryDto? entry) =>
        entry is not null
        && Enum.IsDefined(entry.Kind)
        && PackageRules.AreValid(entry.Id, entry.Name, entry.Version, entry.MinServerVersion)
        && entry.Size is > 0 and <= MaxArchiveBytes
        && PackageRules.IsSha256(entry.Sha256)
        && IsValidUrl(entry.Url)
        && (entry.MediaType is null || Enum.IsDefined(entry.MediaType.Value))
        && (entry.Category is null || Plugin.Abstractions.PluginDescriptor.IsValidId(entry.Category));

    private static bool IsValidUrl(string? url) =>
        url is { Length: > 0 and <= 2000 }
        && (PackageRules.IsSafePath(url)
            || (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme == Uri.UriSchemeHttps && absolute.UserInfo.Length == 0));
}
