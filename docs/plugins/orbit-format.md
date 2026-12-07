# Orbit package and catalog format, version 1

How a store of Orbit (DECISIONS.md D-05) publishes packages, and how a Stratos server checks them before it installs
anything (ORB-01). The wire types are in `Stratos.Sdk.Store` (MIT); the checks are `CatalogVerifier` and
`PackageVerifier` in `Stratos.Core.Store`.

## 1. Package

A package is a ZIP archive. At its root, `stratos-package.json` (`PackageManifestDto`):

| Field | Meaning |
|---|---|
| `formatVersion` | 1 |
| `id`, `kind` | the package's identifier (plugin-identifier format) and `plugin` or `app` |
| `name`, `version` | shown name; Semantic Versioning 2.0.0 |
| `minServerVersion` | the oldest server it works with |
| `maintainerContact` | an e-mail address or an https URL (D-18) |
| `licenses` | SPDX identifiers of what it contains |
| `permissions` | `name` + `description` in plain words, shown to the admin before install |
| `files` | every other file: `path`, `size`, `sha256` (lowercase hex), `rid` (`linux-x64`, `win-arm64`, … or absent for all platforms) |

A server installs the files without a `rid` and those for its own runtime identifier (binaries per RID).

The archive holds exactly the manifest and the listed files (folder entries, as `zip -r` writes them, are ignored); no
link, device or other special entry. A path means the same file on every system: no empty, `.` or `..` part, no part
ending in a dot or a space, none of `\ : < > " | ? *` or control characters, no Windows device name (`CON`,
`nul.txt`), no two paths that differ only in case or Unicode form, and no file that is also another file's folder. At
most 5,000 files and 2 GiB unpacked, archives at most 1 GiB; the manifest at most 1 MiB. The manifest's name must equal
the catalog entry's.

## 2. Catalog

A store publishes `catalog.json` (`SignedCatalogDto`):

```json
{
  "payload": "<base64url of the UTF-8 JSON of the index>",
  "signatures": [ { "keyId": "3f9a0c1d22b47e10", "signature": "<base64url, 64 bytes>" } ]
}
```

The payload is a `CatalogIndexDto`: `formatVersion` (1), `generatedAt`, `expiresAt`, and `packages`, one entry per
package version: `id`, `kind`, `name`, `version`, `minServerVersion`, `url` (relative to the catalog, or an absolute
https URL), `size`, and the archive's `sha256`.

What is signed with Ed25519 is `stratos-orbit-catalog-v1\n` followed by the **exact payload bytes**: nobody has to
agree on how JSON is written, and a catalog signature can never be mistaken for a signature over anything else the
same key signs. A key ID is the first 16 lowercase hex digits of the SHA-256 of the raw 32-byte public key; every
trusted key with a matching ID is tried.

## 3. What the server checks

1. **Catalog signature.** At least one signature by a key the server trusts for that store must hold, and every
   signature that names a trusted key must hold (a failing one means the payload was changed). Signatures by keys it
   does not know are ignored. Otherwise: `store.catalogSignatureInvalid`, and nothing in the catalog is read.
2. **Catalog content.** The format above, no duplicate (kind, id, version), at most 20,000 entries and 8 MiB:
   otherwise `store.catalogInvalid`.
3. **Validity.** Refused after `expiresAt`, or when `generatedAt` is more than 10 minutes in the future
   (`store.catalogExpired`); a catalog valid for more than 30 days is invalid. A store re-signs its catalog before it
   expires, so an old catalog that still lists a withdrawn package can be replayed for 30 days at most. To close that
   window too, the installer (ORB-02) keeps the newest `generatedAt` it accepted per store and refuses an older one.
4. **Package.** The archive's size and SHA-256 must equal the signed entry; then its manifest must carry the entry's
   id, kind, version and minimum server version; then every file must have exactly the listed size and SHA-256, with
   nothing missing and nothing extra (`store.packageTampered`). Sizes are checked while reading, so a lying archive
   stops at the declared size. A broken format is `store.packageInvalid`.

The signature covers the archive's hash and the archive covers the manifest, so a package that passes is exactly
what the store signed.

## 4. Keys

- **Official store.** Its public keys are **pinned in the server** (`OfficialCatalogKeys.Pinned`), each with an end
  date (`NotAfter`) after which the server no longer trusts it. Configuration cannot add or change one. Until the owner
  creates the key, the list is empty and no official catalog is trusted.
- **Third-party stores** (ORB-03): a store's signatures carry their public keys; the server keeps the keys it saw
  when the admin added the store (trust on first use) and accepts later catalogs only under those keys. Their packages
  are always shown as unverified.

### Downloads (ORB-02)

The package URLs of a catalog are fetched through the server's address guard (no loopback, private or link-local
address, also after redirects), the download stops at the signed size, and the installer follows the contract in
`PackageVerifier`'s remarks (one private file held open from download to the end of unpacking, files hashed again while
unpacking into a staging folder, explicit file modes, every target path checked to stay under the staging folder).

### Key rotation plan (official store)

The private key never touches a CI runner or this repository. It lives offline (a hardware token or an encrypted,
offline machine) with the owner; signing a catalog is a deliberate step.

1. **Planned change** (every two years, or when the signing setup changes):
   1. Create the new key offline; publish its key ID with the release notes.
   2. Release a server version that pins **both** keys.
   3. From then on, sign every catalog with **both** keys. Servers that know only the old key and servers that know
      only the new key both accept it.
   4. When the supported server versions (D-18) all pin the new key, a later release drops the old one; catalogs are
      then signed with the new key only, and the old private key is destroyed. Every pinned key carries an end date a
      little after its planned replacement, so it stops working on its own even on servers that never update.
2. **Compromise** (the private key leaked):
   1. Create a new key at once and release a server version that pins only the new key (security release).
   2. Re-sign the catalog with the new key.
   3. **Older servers keep trusting the leaked key until they update or until its end date.** Whoever holds it can
      sign new catalogs with any dates, so short expiry does not help here: only the update, or the key's end date,
      does. That is why every pinned key has an end date, and why the release notes and SSM's update notice (which do
      not depend on the catalog key) ask admins to update now. A separate offline revocation key, or a split into an
      offline root key and a short-lived online signing key, would shorten this further; it is a decision for the owner
      before the official store opens (ORB-05).
3. **Lost key** (not leaked): as a planned change, without the overlap.

## 5. Tabs and third-party stores (ORB-03)

The server side of the store layout (D-05, owner 2026-10-17), under `/api/v1/store`, for server admins, only with
`Orbit:Enabled=true` (off by default; then no route exists and the server never contacts a store):

| Route | What |
|---|---|
| `GET /official/packages` | The **Official** tab (`OfficialPackagesDto`): the signed Stratos catalog only. Empty while no official key is pinned. |
| `GET /third-party/packages` | The **Third-party stores** tab (`ThirdPartyPackagesDto`): each package with its store, `isUnverified: true`, `runsOutOfProcess: true`; `storeId` narrows it to one store; stores that could not be read are listed apart. |
| `GET /third-party/stores` | The added stores, with the key IDs trusted for each. Empty on a new server. |
| `POST /third-party/stores` | Add by `url`, only with `acceptUnverified: true` ("unofficial, not reviewed by Stratos"). |
| `DELETE /third-party/stores/{id}` | Remove; refused while something installed from it is installed. |

- **Never mixed.** The two tabs are separate routes with separate shapes; no route lists both, and a filter works
  inside one tab only. Filters: `type` (`plugin`, `app`), `mediaType`, `category`, `installed`, `hasUpdate`.
- **Store of origin.** Each listing says its store. "Installed" and "has update" count only for a package installed
  from that same store; the same identifier in another store is a different package, never an update.
- **Adding a store.** The URL is an https URL without user name or password; nothing is fetched before the warning is
  accepted. The catalog is fetched through the address guard (public addresses only, every redirect checked, at most
  12 MiB) and must be signed with keys carried in its signatures; those keys are trusted for the store from then on.
- **No preconfigured store.** A test (`StoreHygieneTests`) checks that migrations create only the official store and
  that no configuration file names a store.

