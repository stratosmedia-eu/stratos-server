# Stratos Privacy Policy

> **Important Notice:** This document is a plain-English privacy policy draft for Stratos software and services. It is not formal legal advice. It is subject to review by the project owner and legal counsel (milestone task LEG-04) before final public release. Items specifically reserved for owner decision or legal confirmation are explicitly marked.

*Last updated: 2026-10-25*  
*Applies to: Stratos Media Server (SMS), Stratos Media Player (SMP), Stratos Server Manager (SSM), Stratos TV Web, and federated Stratos relays (SMRS).*

---

## 1. Our Core Promise: Privacy First

Stratos is built upon a fundamental architectural principle: **you own and control your media and personal data** (Project Decision D-25). Stratos is free, open-source software designed for self-hosting.

- **Zero Advertising:** We do not display ads, sell sponsored placements, or promote third-party commercial content anywhere in our apps, server software, or websites.
- **Zero Tracking and Analytics:** We do not embed third-party analytics SDKs, advertising IDs, or tracking pixels (e.g. no Google Firebase Analytics, no Google Play Services telemetry, no Facebook SDK).
- **Zero Telemetry by Default:** The software transmits no usage metrics, crash logs, or diagnostics back to the developers of Stratos. If optional diagnostic reporting is introduced in future releases, it will be strictly opt-in, clearly documented, and transmitted solely to an official Stratos endpoint—never to a third party.

---

## 2. Self-Hosted Architecture (Where Your Data Lives)

When you use Stratos, you connect to your own Stratos Media Server (e.g. running on your local network, NAS, personal computer, or private virtual server), or a server operated by a family member or friend who invited you.

1. **Your Server, Your Data:** Your user accounts, passwords, profile PINs, watch history, playback progress, library definitions, and file paths are stored directly on the server instance you connect to (in its local SQLite or PostgreSQL database). The developers of Stratos have no access to this database and operate no central cloud repository of user activity.
2. **Local Operation Without Internet:** Stratos servers and player applications are explicitly engineered to function completely on a local area network (LAN) without internet connectivity (Decision D-16). Sign-in, media browsing, playback, and administration do not require any external internet connection.

---

## 3. What the Apps Store on Your Device

Stratos client applications (Stratos Media Player and Stratos Server Manager) store only the minimal operational data required to provide a seamless media playback experience:

| Data Type | Storage Location & Mechanism | Purpose |
|---|---|---|
| **Device Identity & Keys** | Platform secure hardware-backed keystore (`ISecureTokenStore`): Android Keystore (AES-256-GCM), Windows DPAPI, macOS Keychain, Linux Secret Service. | Generates an Ed25519 keypair and unique device ID (UUIDv7) at first launch to authenticate requests and support local remote-control pairing. |
| **Authentication Tokens** | Encrypted in platform secure keystore. (Browser web admin retains tokens in memory only). | Stores session refresh tokens (`signin/{serverId}`) so users do not have to re-enter credentials upon every app launch. |
| **Local Cache** | Local SQLite database file in private application storage. | Caches library listings, metadata, and artwork locally so browsing remains responsive and functions offline. |
| **User Preferences** | Application local preferences / settings. | Stores UI configuration (e.g. chosen theme, language preference, audio enhancement defaults). |

**Cloud Backup & Data Transfer Protection:**  
Stratos Android applications explicitly disable automatic OS-level cloud backups (`android:allowBackup="false"`) and define data-extraction rules excluding app files from device-to-device transfers. Sensitive sign-in tokens and device keys never leave the physical device through operating system backup channels.

---

## 4. Outside Services (Configurable by Server Administrator)

The Stratos server does not contact external third parties unless the server administrator explicitly enables features that require outbound communication (Decision D-25). Stratos Server Manager provides a clear overview of all active external connections. All outbound HTTP connections from the server are guarded by strict Server-Side Request Forgery (SSRF) filters preventing connections to private or loopback addresses.

When enabled by the server administrator, the server may contact:

1. **Online Metadata Providers:**
   - Services such as The Movie Database (TMDb), MusicBrainz, the Cover Art Archive, and LRCLIB to retrieve movie, television, and music metadata, cover art, and lyrics.
   - Where a provider requires an API key (e.g. TMDb), the server administrator supplies their own key. Queries contain only media search strings or catalog identifiers; no user identity or watch history is sent to metadata providers.
2. **External Authentication (OpenID Connect / OIDC):**
   - If an administrator configures single sign-on via an external identity provider (e.g. Keycloak, Authentik, Pocket ID, Google), the server contacts that provider to validate login tickets. Client apps never communicate directly with the third-party identity provider.
3. **Software & Extension Catalogs (Orbit):**
   - The server contacts the official Orbit catalog (`orbit.stratosmedia.eu`) or administrator-specified third-party repositories to check for plugin, application, or theme updates.
4. **Online Subtitle Services:**
   - If enabled by the administrator, the server queries configured subtitle services (e.g. OpenSubtitles) using search hashes or title names to download matching subtitles.

---

## 5. Federated Relays (Optional Connectivity)

Stratos supports an optional, federated relay system (SMRS, Decision D-23) to facilitate remote access when direct connection or port forwarding is unavailable. Relays are entirely optional; local network streaming and direct remote access (via VPN, reverse proxy, or dynamic DNS) do not use relays.

When a server or client uses a relay:
- **Identity Service:** Federated relays allow authentication using a Stratos ID (`user@relay`). Public identity keys and revocations are signed and synchronized across relays. User password hashes, passkeys, and account recovery credentials stay securely on the user's home relay.
- **Connection Assistance (Signaling):** Relays facilitate STUN and hole-punch signaling to establish direct peer-to-peer connections. Signaling payloads are capped (max 2 KB) and never carry media content. Relays retain IP addresses only for transient periods strictly necessary to enforce rate limits and prevent abuse; no connection history or activity graphs are recorded.
- **Media Relay (TURN-like):** Off by default. If enabled by an operator, streams passing through a relay are **end-to-end encrypted (E2EE)**. The relay operator forwards encrypted packets only and cannot inspect media streams, metadata, or authentication tokens in cleartext.

---

## 6. Server Status Page

Stratos Media Server provides a lightweight status page (`/status`, Decision D-30). By default:
- On the local home network, `/status` displays aggregated counts only (number of active streams, transcode slots, scan queue length) without requiring authentication. It **never displays user names, profile identities, or media titles** to unauthenticated local callers.
- Detailed status information (who is watching what) requires authentication as a server administrator or designated status viewer.
- Remote access to `/status` from outside the home network is disabled by default.

---

## 7. Diagnostics Bundle & Troubleshooting Data

Stratos Media Server allows an administrator to download a diagnostics bundle (`GET /api/v1/system/diagnostics`, Decision OPS-02) for technical support and troubleshooting.

- **Strictly Local and Manual:** The diagnostics bundle is never generated automatically and **never transmitted from the server on its own**. There is zero background reporting. The archive is created on demand by an authenticated server administrator and downloaded directly to the administrator's own machine. The administrator retains sole custody and decides whether and with whom to share it.
- **What the Diagnostics Bundle Holds:**
  - System environment summary (operating system, host architecture, .NET runtime version, and server version).
  - Effective server configuration with **all sensitive credentials masked** (passwords, tokens, API keys, and hashes are redacted, and private local folder paths are replaced with generic tokens).
  - The tail of recent application logs to help diagnose crashes or hardware transcoding errors.
- **What the Diagnostics Bundle Never Holds:**
  - No database contents, media library files, or media filenames.
  - No user accounts, profiles, PINs, or watch history.
  - No raw passwords, cryptographic keys, authentication tokens, or external service secrets.

---

## 8. Scanner Traps and Temporary Defense Blocks

To protect against automated malicious internet probes, Stratos Media Server implements proactive scanner traps on the public port (SEC-08):

- **Decoy Paths:** Attackers scanning for common web application vulnerabilities (such as `/wp-admin` or `/phpmyadmin`) hit decoy traps.
- **Address-Free Privacy:** When a remote caller triggers a scanner trap, the server places a temporary block on the connection. The block list **keeps no IP address**. Instead, each blocked caller is recorded solely by an anonymous, one-way hash identifier alongside the triggered trap reason.
- **Volatile and Ephemeral:** Temporary blocks are stored exclusively in volatile server memory (RAM). **Every block ends automatically when the server restarts.** Blocks can also be cleared manually by the server administrator or automatically expire after a configured duration (0 to 9,999 days; 0 indicates the block persists until the next restart).

---

## 9. User Rights and Data Control

Because Stratos is self-hosted:
- **Access, Correction, and Portability:** You have direct access to your data. Account holders can view, edit, or export profile details, playlists, favourites, and watch histories directly through the apps or database management tools.
- **Deletion:** Server administrators can delete accounts, profiles, libraries, or the entire database at any time. When an account or profile is deleted, all associated watch records and tokens are permanently removed from the server. Uninstalling a client app removes all cached data and securely stored device keys from your device.

---

## 10. Decisions Reserved for Owner & Legal Counsel

*The following administrative and governance details will be finalized by the project owner and reviewed by legal counsel under milestone task LEG-04 before the public release (M3):*

1. **[Owner / Legal Review] Formal Legal Entity:** Definition of the formal data controller entity (individual project founder vs. future legal foundation/organisation `stratosmedia-eu`).
2. **[Owner / Legal Review] Dedicated Contact Mailbox:** Specification of an official legal and privacy contact email (e.g. `privacy@stratosmedia.eu`). Until established, inquiries are routed through the public GitHub project repository.
3. **[Owner / Legal Review] Jurisdiction & Governing Law:** Formal statement of applicable European Union and national data protection laws (e.g. GDPR / Croatian Personal Data Protection Act).
4. **[Owner / Legal Review] Official Relay Terms:** Finalized retention schedules and operational privacy declarations for the official public coordinator relays (`relay1.stratosmedia.eu`).

---

## 11. Contact Information

Until a dedicated legal contact email is activated by the project owner, any privacy-related questions or security notices regarding Stratos software can be raised via our official project repository:

- **GitHub Project:** [https://github.com/stratosmedia-eu/Stratos](https://github.com/stratosmedia-eu/Stratos)
- **Security Disclosures:** Refer to `SECURITY.md` in the project repository for vulnerability reporting procedures.
