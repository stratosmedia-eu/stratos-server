<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Records of processing (template)

> **General information, not legal advice.** This template helps you keep the record that GDPR Article 30 asks for.
> Whether you need one, and what it must say for your case, is for you to check, or for a lawyer.

## You host friends: when this record is needed

If you host people outside your household (see [You host friends: your duties](you-host-friends.md)), you are legally considered the **controller** for their personal data under the GDPR (the Article 2(2)(c) household exemption stops applying).

GDPR Article 30 asks a controller to keep a written record of processing activities. This document provides an Article 30 template with the categories of data Stratos processes already filled in as an example, alongside an empty copy for your records.

A household that runs its own server solely for family members living together is, in most cases, outside the scope of the GDPR. You may still find this record useful for operational clarity.

## Part 1: fill in (copy this part)

| Field | Your entry |
|-------|-----------|
| Controller (you) and contact | |
| Your server's name and address | |
| Date of this record, and date of last review | |
| Purpose of the processing | Sharing your media library with the people you invite |
| Categories of people | |
| Categories of personal data | (see Part 2 for what Stratos holds) |
| Recipients (outside services you turned on) | (see Part 2; empty if none) |
| Transfers outside the EU/EEA | (any outside service or relay in another country, and the basis for the transfer) |
| Retention periods | (your settings; defaults in Part 2) |
| Security measures | See [Security settings](security.md) and the sign-in rules there |
| How people can exercise their rights | (how a person asks you; see [You host friends](you-host-friends.md)) |

## Part 2: example for a Stratos server (filled in)

This column shows what a server holds with the default settings. Check it against your own server and change it where
it differs.

| Data | Whose | Why it is kept | Recipients | Retention (default) |
|------|-------|----------------|-----------|---------------------|
| Account: name, e-mail address, password (stored only as a hash) | Each invited person | Sign-in and access | None | While the account exists |
| Profiles: name, settings, PIN (hash) | Each person in the household | Choosing a profile, rating group | None | While the profile exists |
| Watch history, ratings, playback positions | Each profile | Continue watching, recommendations | None | While the profile exists; you may set a shorter limit (planned) |
| Sign-in and session records (time, client type) | Each signed-in person | Security, sign-in | None | Until the session ends, plus 7 days (planned) |
| Devices registered | Each person | Remote sign-in | None | While the device is registered |
| Invites (note, libraries, expiry) | The person invited | Access | None | Until the invite is used or expires |
| Server logs (no watch history) | Whoever uses the server | Operation, faults | None | 14 days (planned) |
| Audit trail: sign-ins, access changes, settings (no content) | Admins and the people affected | Accountability, security | None | Not yet set (planned) |
| Outside services (metadata, subtitles, etc.) | What the service needs to answer, such as a title | Fetching information | Only the services you turned on | Set by each service; check its terms |
| Relay connection help (if you use a relay) | Stratos ID and connection data | Finding the server | The relay you use | Abuse log 7 to 14 days (planned) |

## Part 3: empty copy to print

| Data | Whose | Why it is kept | Recipients | Retention |
|------|-------|----------------|-----------|-----------|
| | | | | |
| | | | | |
| | | | | |

## Keeping it current

- Review the record when you add a person, turn on an outside service, or change a retention setting.
- Keep the record next to your server's settings, not on the server itself.
