<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# You host friends: your duties

> **General information, not legal advice.** This page explains the general idea behind the GDPR as it touches a
> media server. It does not tell you what the law requires in your country or your case. For that, ask a lawyer.
> Stratos makes no claim to certification or legal effect.

## When this applies to you

The GDPR has a **household exemption**: it does not cover personal data you handle only for your own family or home.
Your own household, with no one from outside it, is most likely covered by that exemption.

The exemption stops being a safe assumption once you give access to people **outside your household**: friends, a
second household, or other family you are not living with. For those people you are probably the **controller** of their
data. A controller decides why and how the data is used, and carries the duties below.

## What Stratos gives you

Stratos has these tools for admins:

- **Export one person's data**: a machine-readable copy for them (planned, GDPR-01).
- **Delete an account completely**: its profiles, watch history, ratings, sessions and tokens (planned, GDPR-02).
- **Limit how long data is kept**: retention for logs, watch history and sessions (planned, GDPR-03).
- **An audit trail** of sign-ins, access changes and settings, without content (basic trail: planned, D-33).
- **A records template** for your own paperwork: [Records of processing](records-of-processing.md).

Until those planned tools exist, Stratos cannot do these for you. Today you have the records template and your own
notes.

## What you still must do yourself

- **Tell people what you keep.** Tell each person you invite what the server stores about them, why, and for how long.
  The records template lists it.
- **Answer a request within one month.** When a person asks for a copy of their data or asks you to delete it, answer
  within one month of the request. Stratos does not answer for you.
- **Keep the record current.** Update the records template when you add people, turn on an outside service, or change
  a retention setting.
- **Keep the server secure.** See [Security settings](security.md).
- **Watch outside services.** Only the outside services you switch on receive any data. Each one has its own terms.

## Where the relay fits

A Stratos relay only helps devices find each other and connect. **The official relays never carry your media.** No video
or audio passes through them. A relay that does carry media (end to end encrypted) exists only on third-party or
self-hosted relays, and you must switch it on yourself for each relay. Whoever runs that relay is then also part of your
records. See [Records of processing](records-of-processing.md).
