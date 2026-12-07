# Invites

The server admin invites family and friends; each invited person gets an **account of their own** (a household, with
its own profiles, PINs and rating groups) and signs in with their own e-mail address and password. Only the server
admin invites; an invited person cannot invite anyone (DECISIONS.md D-16).

## Making an invite

`POST /api/v1/invites` (server admin), for example:

```json
{ "isHousehold": false, "libraryIds": ["…"], "maxConcurrentStreams": 2, "expiresInHours": 48, "note": "For Marko" }
```

| Field | Default | Meaning |
|-------|---------|---------|
| `isHousehold` | `false` | Family you trust: every library (also later ones) and no stream limit. Otherwise a guest who sees `libraryIds` only. |
| `libraryIds` | none | The libraries of a guest. Must be empty for a household. |
| `maxConcurrentStreams` | household 0 (none), guest 5 | Streams at once for the whole new account. |
| `allowsRemoteSignIn` | `true` | Whether the account may sign in from outside your home network when [remote sign-in is limited](security.md#remote-sign-in-for-selected-accounts). |
| `expiresInHours` | 168 (7 days) | 1 to 720 (30 days). |
| `note` | none | For your own list, up to 200 characters. |

The answer holds the **code** (`K7QM-3XPA-RW9D`) and the **link** (`https://<your server>/invite#K7QM-3XPA-RW9D`; the
first `Stratos:Network:ExternalUrls` entry, otherwise the address you called). The link is also what a QR code
carries. **They are shown only this once**: the server keeps a hash of the code. The code sits after `#`, so it never
reaches a server log or a proxy.

## Redeeming

`POST /api/v1/invites/redeem` (no sign-in) with the code, an e-mail address, a password and a profile name creates the
account; its first profile is the account admin. The code works **once**. A code that is unknown, used, expired or
withdrawn always gets the same answer (`404`, `invite.invalid`), and redeeming is limited like sign-in (`429` after
`AuthPermitPerMinute` tries a minute from one address, fewer from outside). A weak password or an e-mail address in use
leaves the invite unused, so the person can try again.

## The list

`GET /api/v1/invites` lists every invite, newest first, with its status (`pending`, `redeemed`, `expired`, `revoked`),
who made it, when, and which account it created; it never shows a code. Invites stay in the list after they are used,
run out or are withdrawn: the list is the record of who was invited. The server log also notes each new, withdrawn and
redeemed invite, and each code that did not work, with the caller's address.

`DELETE /api/v1/invites/{id}` withdraws an unused invite at once. A used invite cannot be withdrawn; change or delete
the account it created instead (`/api/v1/accounts/{id}`).
