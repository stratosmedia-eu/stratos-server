# Security Policy

Stratos takes security and user privacy seriously. We appreciate the efforts of security researchers and community members who help keep Stratos secure.

This document describes how to report security vulnerabilities, what components are in scope, our supported versions, and what you can expect during the disclosure process.

---

## Reporting a Vulnerability

Please **do not** report security vulnerabilities via public GitHub issues, public discussions, or public chat channels.

Instead, please report security issues through one of the following private channels:

### 1. GitHub Private Vulnerability Reporting (Preferred)

You can report vulnerabilities privately directly through GitHub:
- Navigate to the **Security** tab of the repository at [github.com/stratosmedia-eu/Stratos](https://github.com/stratosmedia-eu/Stratos/security/advisories/new)
- Click **"Report a vulnerability"**
- Fill in the advisory form with vulnerability details and reproduction steps

This allows coordinated discussion, patch collaboration, and CVE assignment in a confidential environment.

### 2. Email

There is no security email address yet; one will be added here when the project has its own mailbox. Until then,
please use GitHub's private reporting above. Please do not report vulnerabilities in public issues, discussions or
pull requests.

---

## Response Promise

Stratos is a volunteer, non-commercial open-source project, so responses are **best effort**. We aim to reply to
a report **within 7 days**, and we will keep you informed while we work on it. Serious issues are fixed first.

Once the maintainer reviews the submission:
1. We will acknowledge receipt of your report.
2. We will investigate and confirm whether the reported vulnerability affects Stratos.
3. If confirmed, we will collaborate on a fix, agree on a coordinated disclosure date, and publish a security advisory alongside a patched release.

---

## Supported Versions

During pre-release development, only the latest commit on the `main` branch receives security fixes. Once stable releases begin (starting with Milestone 3 / `release/0.1`), the following policy applies:

| Version | Supported | Notes |
|---------|-----------|-------|
| `main` (development) | :white_check_mark: | Active development branch |
| `release/0.x` (current stable minor) | :white_check_mark: | Latest patch release (`v0.x.y`) |
| `< 0.x` (prior minor releases) | :x: | Users are encouraged to upgrade to the current release |

Security patches are backported to the current supported release branch. We do not issue security patches for outdated or unsupported releases.

---

## Scope

### In Scope

The following first-party components maintained in this repository are in scope for security reports:

- **Stratos Media Server (SMS)** (`src/sms/`):
  - REST API authentication, session tokens, Ed25519 JWT signing, and authorization
  - Host security, trusted proxy handling, and SSRF guard (`Stratos.Core.Net`)
  - File system isolation and path traversal guards (`LocalStorageProvider`, library root restrictions)
  - Subprocess safety (FFmpeg runner argument injection prevention)
  - Jellyfin compatibility layer (`Stratos.Plugin.JellyfinCompat`)
  - Out-of-process external plugin supervisor and boundary isolation (`Stratos.Plugin.Abstractions`)
- **Stratos Client Applications**:
  - Stratos Server Manager (SSM) Uno client application (`src/ssm/`) and the Stratos Media Player (SMP) forks of the Moonfin apps (`src/apps/`)
  - SMP-TV Web (TypeScript client for Samsung Tizen, LG webOS, and TV platforms) (`src/smp-tv-web/`)
  - Standalone media-type client applications (e.g. Stratos Audio)
  - Platform secure credential storage (`ISecureTokenStore`, Keystore, Keychain, DPAPI, libsecret)
- **Shared Libraries & SDK** (`src/shared/`):
  - `Stratos.Sdk` and `Stratos.Plugin.Abstractions`
  - Relay protocol contracts and shared serialization
- **Built-in Plugins** (`src/sms/plugins/`):
  - First-party plugins: Video, Music, Audiobooks, Podcasts, Ebooks, Comics
- **Stratos Media Relay Server (SMRS)** (`src/smrs/`):
  - Relay signaling, rendezvous, STUN, and hole-punch protocols
  - End-to-end encrypted media forwarding
  - Federated OIDC identity and directory synchronization
- **Orbit Store Format**:
  - Package manifest validation, store signature checking, and sandboxing rules
  - Theme package parsing and token schema validation (no executable code permitted)

### Out of Scope

The following scenarios are considered out of scope:

- **Third-party plugins and third-party Orbit repositories:**
  Vulnerabilities in plugins or repositories maintained by third parties outside the `stratosmedia-eu` organization.
- **Upstream external services:**
  Vulnerabilities in external metadata or lyric providers (e.g., TMDb, LRCLIB, OpenSubtitles).
- **Physical device access & rooted/compromised environments:**
  Attacks requiring physical access to an unlocked device, or running on jailbroken/rooted client devices where operating system security guarantees (e.g. Android Keystore, iOS Keychain) are compromised.
- **Social engineering & phishing:**
  Attacks targeting project maintainers, server administrators, or users through social engineering or phishing.
- **Self-hosted deployment misconfigurations:**
  Issues resulting from intentional administrative choices outside Stratos's control, such as:
  - Exposing plain-HTTP endpoints to the public internet with HTTPS redirection disabled
  - Running behind an untrusted reverse proxy without configuring `TrustedProxies`
  - Enabling test modes in production (e.g., `RelaxedPasswordsForTesting`)
- **Volumetric Denial of Service:**
  Attacks that simply overwhelm server or relay network bandwidth or compute capacity without an underlying algorithmic flaw.
- **Public API documentation:**
  The OpenAPI document at `/openapi/v1.json` is intentionally public and unauthenticated by design.

---

## What to Include in a Report

To help us triage and resolve the issue quickly, please provide as much of the following information as possible:

1. **Component and Version:**
   The affected product (e.g., SMS, SMP, SMRS), release version tag, or git commit hash.
2. **Vulnerability Type and Severity:**
   A description of the vulnerability category (e.g., SSRF, privilege escalation, path traversal, authentication bypass) and your assessment of severity/impact.
3. **Step-by-Step Reproduction:**
   Clear, reproducible steps, curl commands, or script demonstrating the issue.
4. **Proof of Concept (PoC):**
   A minimal, harmless proof of concept. Please avoid exploiting the issue beyond what is necessary to demonstrate the risk.
5. **Environment & Configuration:**
   Operating system, deployment method (Docker, bare metal), database provider (SQLite / PostgreSQL), and any non-default security settings needed to reproduce.
6. **Suggested Fix (Optional):**
   If you have recommendations or an idea of how to remediate the vulnerability, please share them.

---

## Coordinated Disclosure & Safe Harbor

### Coordinated Disclosure

We believe in coordinated vulnerability disclosure:
- We ask researchers to keep details of any discovered vulnerability confidential until we have released a fix and published an advisory.
- We will work with you to agree on a coordinated disclosure timeline.
- We will credit you in our release notes and security advisories (unless you prefer to remain anonymous).

### Safe Harbor

If you make a good faith effort to comply with this policy during your security research:
- We will consider your research to be authorized and lawful.
- We will not initiate or support legal action against you regarding your research.
- We will work with you to understand and resolve the issue promptly.

To remain within safe harbor, we ask that you:
- Test only against your own self-hosted Stratos instances or local test setups. Never test against instances operated by others without their explicit written permission.
- Avoid violating the privacy of others, destroying data, or interrupting/degrading services.
- Give us reasonable time to investigate, patch, and release a fix before sharing vulnerability details publicly.
- Comply with all applicable laws during your research.
