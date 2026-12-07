<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Checking that a release is genuine

Every Stratos release artefact is signed by the release workflow on GitHub (CRA-07, D-32): the Android `.aab` and `.apk`,
the server and relay images, the relay `.deb` and any installer. No key is involved; the signature is tied to the workflow
that built the artefact. Check it before you install, especially when the file did not come straight from the official
release page.

## With the GitHub CLI (every release)

Install the GitHub CLI (`gh`), sign in with `gh auth login`, then (the file names here are examples; use the one you
downloaded):

```bash
gh attestation verify stratos-media-player-1.0.0.apk --repo stratosmedia-eu/Stratos --signer-workflow stratosmedia-eu/Stratos/.github/workflows/sign-release.yml
```

For an image, check the exact digest you run:

```bash
gh attestation verify oci://ghcr.io/stratosmedia-eu/stratos@sha256:<digest> --repo stratosmedia-eu/Stratos --signer-workflow stratosmedia-eu/Stratos/.github/workflows/sign-release.yml
```

"Verification succeeded" means the file is byte for byte what the Stratos release workflow built, and the output names the
commit it was built from. Any other answer means: do not install it.

While the repository is private (until the pre-release), only accounts with access to it can read its attestations.

Each release also carries `SHA256SUMS`; `sha256sum --check SHA256SUMS` in the download folder compares your files with it.

## With cosign (once the releases also carry cosign signatures)

Cosign signatures are not switched on yet: they would write the repository and the artefact digests to the public
Sigstore log, which needs the owner's decision first. When they are on, each file has a `<file>.sigstore.json` bundle:

```bash
cosign verify-blob stratos-media-player-1.0.0.apk --bundle stratos-media-player-1.0.0.apk.sigstore.json --certificate-identity-regexp '^https://github.com/stratosmedia-eu/Stratos/\.github/workflows/sign-release\.yml@' --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

and an image is checked with:

```bash
cosign verify ghcr.io/stratosmedia-eu/stratos@sha256:<digest> --certificate-identity-regexp '^https://github.com/stratosmedia-eu/Stratos/\.github/workflows/sign-release\.yml@' --certificate-oidc-issuer https://token.actions.githubusercontent.com
```
