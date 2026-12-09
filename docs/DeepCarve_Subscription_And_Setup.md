# DeepCarve subscription check and shop setup at sign-in

For DeepCarve's website team. Written 2026-12-06.

DeepCarve for CorelDRAW and DeepCarve Files are ready to do two new things when someone signs in:

1. **Subscription lock.** The DeepCarve tools work only for a signed-in user whose shop has an active
   DeepCarve subscription. CorelDRAW itself, the user's drawings and saving drawings are never blocked.
2. **Shop setup at sign-in.** When DeepCarve holds a newer shop setup file (`.dcsetup`, see
   `docs\ShopSetupFile.md`) for the shop, the add-on downloads it, checks it and applies it.

Both are built on our side and **switched off**. Nothing changes for users until the site sends what this
page describes and we turn our side on (last section). While it is off the add-on makes no new calls.

## What the site sends: the signed answer

After sign-in the add-on asks DeepCarve for one small **signed answer**. It is two fields:

```json
{
  "payload": "{\"format\":1,\"orgId\":\"42\",\"userId\":\"317\",\"subscription\":{\"active\":true,\"ends\":\"2027-01-31T00:00:00Z\"},\"offlineDays\":14,\"issued\":\"2026-12-06T15:04:05Z\",\"expires\":\"2026-12-20T15:04:05Z\",\"setup\":{\"version\":7,\"sha256\":\"9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08\",\"url\":\"https://api.deepcarve.online/v1/addon/setup/42/7\"}}",
  "signature": "kZ3x...base64...Q=="
}
```

- `payload` is a **string** that holds JSON. It is not a nested object. The add-on checks the signature
  against the exact bytes of this string, so it must reach the add-on unchanged (it is fine that it is
  escaped inside the outer JSON; the add-on reads the string value, then parses it).
- `signature` is the signature of that string, in standard base64 (with `+`, `/` and `=` padding).

### The fields inside `payload`

Here is the same payload laid out so it is easy to read:

```json
{
  "format": 1,
  "orgId": "42",
  "userId": "317",
  "subscription": { "active": true, "ends": "2027-01-31T00:00:00Z" },
  "offlineDays": 14,
  "issued": "2026-12-06T15:04:05Z",
  "expires": "2026-12-20T15:04:05Z",
  "setup": {
    "version": 7,
    "sha256": "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08",
    "url": "https://api.deepcarve.online/v1/addon/setup/42/7"
  }
}
```

| Field | What it is |
|---|---|
| `format` | Always `1` for now. A later layout gets a new number. |
| `orgId` | The shop's organization id, the same value as `user.fk_organization_id` in `/api/auth/session`. Send it as text. |
| `userId` | The signed-in user's id, the same value as `user.id` in `/api/auth/session`. Send it as text. |
| `subscription.active` | `true` when the shop's subscription is paid up and in force right now, otherwise `false`. |
| `subscription.ends` | When the paid time runs out (UTC, see times below), or `null` when it has no end date. The add-on treats a past `ends` as not active. |
| `offlineDays` | How many days the tools keep working without a fresh check (for example when the shop's internet is down). Whole number. When missing the add-on uses **14**. |
| `issued` | When the site made this answer (UTC). |
| `expires` | When this answer stops being good (UTC). We suggest `issued` plus `offlineDays` days, so both agree. |
| `setup` | The shop setup the shop should be using, or `null` when the shop has none. |
| `setup.version` | A whole number that goes up each time the shop's setup file is changed. Shown to the user. |
| `setup.sha256` | The SHA-256 of the exact bytes of the setup file, as 64 lowercase hex letters. |
| `setup.url` | Where the add-on downloads the file. Must be `https://api.deepcarve.online/...` (see below). |

Rules for the payload:

- **Times** are UTC in the form `2026-12-06T15:04:05Z` (ISO 8601 with a `Z`). Fractions of a second are
  allowed but not needed.
- **Never** put the email, name, password, token, cookie or anything secret in the payload. The add-on
  keeps the signed answer in a plain file on the PC (it is not secret), so treat it as readable by anyone
  who uses that PC.
- Extra fields are ignored by the add-on, so the site may add fields later without breaking anything.
- An inactive shop should still get a signed answer, with `"active": false`. That lets the add-on show
  the plain lock message right away instead of waiting for the old answer to run out.

## How to sign it

- **Algorithm:** RSA with a 2048-bit key, SHA-256, PKCS#1 v1.5 padding (often called `RS256` or
  `sha256WithRSAEncryption`). This is the one the add-on's .NET Framework checks without extra parts.
- **What is signed:** the exact UTF-8 bytes of the `payload` string. Nothing else: no whitespace is added,
  nothing is sorted or rebuilt. Make the payload string once, sign it, and send that same string.
- **The private key** stays on DeepCarve's server only. It never goes into the website's pages, the
  add-on, email or source control.

Make the key pair once (OpenSSL):

```sh
openssl genrsa -out deepcarve-addon-license-private.pem 2048
openssl rsa -in deepcarve-addon-license-private.pem -pubout -out deepcarve-addon-license-public.pem
```

Sign an answer (Node.js; `crypto.sign` with an RSA key uses PKCS#1 v1.5 by default):

```js
const crypto = require('crypto');

function signedAnswer(fields, privateKeyPem) {
  const payload = JSON.stringify({ format: 1, ...fields });
  const signature = crypto
    .sign('sha256', Buffer.from(payload, 'utf8'), privateKeyPem)
    .toString('base64');
  return { payload, signature };
}
```

Give us the **public** key as its two numbers, the modulus (`n`) and the exponent (`e`), in standard
base64. .NET Framework 4.8 cannot read a PEM file directly, so the add-on holds these two numbers:

```js
const jwk = crypto.createPublicKey(publicKeyPem).export({ format: 'jwk' });
console.log('modulus  :', Buffer.from(jwk.n, 'base64url').toString('base64'));
console.log('exponent :', Buffer.from(jwk.e, 'base64url').toString('base64')); // usually AQAB
```

Sending us the public PEM file is fine too; we convert it. The public key is not secret. The modulus
should have no leading zero byte (256 bytes for a 2048-bit key); the add-on drops one if it is there.

Only one public key is built into each add-on release. A new key pair needs a new add-on release, so keep
the private key safe and backed up.

## Where the add-on asks for it (suggested endpoint)

We suggest a new API call next to the others:

```
GET https://api.deepcarve.online/v1/addon/license
Authorization: Bearer <accessToken>
Accept: application/json
```

- It answers `200` with `{ "payload": "...", "signature": "..." }` for the signed-in user.
- `401` when the token is missing or has run out (the add-on already handles that like every other call).
- The answer is made fresh on every call (do not cache it for other users).

Putting the same two fields in the `/api/auth/session` answer (for example as `addonLicense`) would work
too. Tell us which one the site does, and the exact path, before we turn our side on.

The add-on asks at **sign-in** (when the user presses Sign in, or signs in as someone else). When CorelDRAW
or DeepCarve Files starts with a kept sign-in it asks only when it keeps no answer or the kept one is more
than 6 hours old (one small call). It never asks on a tool run. Between checks it uses the last good answer
it kept.

## How the shop setup file is hosted

- The file is the shop's normal `.dcsetup` file (JSON, UTF-8, at most 5 MB), the same file a shop makes
  with **Save shop setup** in the DeepCarve Settings docker. See `docs\ShopSetupFile.md` for what is in it.
- Host it on the API host only: `https://api.deepcarve.online/...`. The add-on refuses any other address,
  and refuses plain `http`.
- The add-on downloads it with a plain `GET` and expects the file bytes in the answer (status `200`, no
  redirect: a redirect is refused). It carries the usual `Authorization: Bearer` token (sent only to
  `https://api.deepcarve.online`), but the site should not depend on the token or the address being secret: what makes the download trusted is that its SHA-256 must equal `setup.sha256` in
  the signed answer. A file that does not match is thrown away.
- Each version must stay at its address with the same bytes while signed answers that name it can still
  be good (at least `offlineDays` days). Give a new version a new address (for example with the version
  number in it), rather than changing the bytes behind an old address.
- When the shop has no setup, send `"setup": null`.

What the add-on does with it:

1. At sign-in (or when a fresh answer was asked for), when the signed answer says `active`, it compares
   `setup.sha256` with the fingerprint of the setup it last applied on this PC (an inactive shop's setup is
   never downloaded). A setup that failed last time is tried again at the next sign-in; one that is already
   applied is not downloaded again. When CorelDRAW and DeepCarve Files both sign in at once, only one of them
   downloads and applies it.
2. When they differ it downloads the file, checks the SHA-256, reads it, and applies it. Applying makes a
   backup of the user's current settings first (the user can undo it in the Settings docker).
3. It remembers the new fingerprint and tells the user: *Shop setup updated (version 7, December 6, 2026).*
4. Any failure (no internet, wrong address, wrong SHA-256, a file it cannot read) is told in plain words
   and the user's current settings stay as they are.

## Offline days and times

- The tools keep working without a fresh check for `offlineDays` days after the `issued` time of the last
  good answer (14 when missing), as long as that answer said `active` and has not passed `expires`. The days
  count from the signed `issued` time, not from a time kept in the plain file, so editing that file cannot
  stretch them. This is why each answer must be made fresh with a new `issued`.
- After that the tools lock until the user signs in again with a working connection.
- The add-on keeps the latest time it has seen (the PC clock and the `issued` time of each good answer).
  If the PC clock is later found set back before that time, the tools lock until the next sign-in.
- Exact clock allowance: up to **10 minutes** behind the latest time seen is allowed (normal drift). A new
  answer is refused when the PC clock is more than **1 hour** behind its `issued` time, so a PC whose clock
  is more than an hour behind the server cannot take fresh answers until its clock is set right. A fresh
  answer is checked against its own `issued` time only, so a PC whose clock was once ahead can sign in again
  as soon as its clock is right.
- **`issued` must go up with each answer.** An answer whose `issued` is older than the one the add-on
  already keeps for the same user is refused (this stops an old "active" answer being sent again).
- The add-on also refuses an answer that is for a different organization or user than the one signed in.
- **Signing out** clears the kept answer on that PC, in both CorelDRAW and DeepCarve Files (they share
  it), so the tools lock until the next sign-in. A program that is still signed in asks for a fresh answer
  by itself (at most once a minute) the next time a locked tool is used.

## What the user sees when it is locked

All DeepCarve tools (the toolbars, the DeepCarve menu, the Tools docker, the Shape Builder, changes in the
Settings docker, proofs, plot files and uploads in the DeepCarve docker, and DeepCarve Files) show one
message:

> Sign in to DeepCarve with an active subscription to use the DeepCarve tools.

with a **Sign in** button where there is one. Signing in always works. CorelDRAW, the user's drawings and
saving drawings are never touched.

Exactly what locks when this is turned on:

- Tool runs from the toolbars, the DeepCarve menu and the Tools docker buttons, and every Tools docker
  panel action.
- The Shape Builder (every action except its first `hello`).
- Settings changes: `toolSettings.set` / `toolSettings.reset`, `granite.switch` / `granite.newGranite`,
  `engraveByColor.apply`, and applying or undoing a shop setup by hand. (The shop setup DeepCarve sends at
  sign-in is applied by the sign-in step and is not locked.)
- DeepCarve docker: `getArtwork`, `submitProof`, `uploadProof`, `submitPlot`, `uploadPlot`, `placeFile`,
  `timer.sendToDeepCarve` (sample proofs too).
- DeepCarve Files: `pickFile`, `dropFile`, `useFile`, `submitProof`, `uploadProof`, `submitPlot`,
  `uploadPlot`.

A locked page action answers `{ "error": "<the message above>", "locked": true }`.

Never locked: signing in and out, Help, opening the dockers or DeepCarve Files, the order lists, the user's
own saved files and folders, and anything CorelDRAW does when a drawing is opened or saved.

## How secure is this

- **The answer cannot be faked.** Only DeepCarve's server holds the private key. Without it nobody can
  make a signature the add-on accepts. Changing even one letter of the payload (for example `false` to
  `true`) makes the signature fail.
- **It runs out.** Every answer has an `expires` time and an offline-days limit, so an old answer from
  when the shop was paid up stops working.
- **Turning the clock back is caught in normal use.** The add-on remembers the latest time it has seen and
  locks when the clock is earlier than that. Someone who also puts back old copies of the add-on's files
  can stretch it only up to the answer's `expires` time, which is why `expires` should be short.
- **It is tied to the person.** An answer copied from another shop's PC is refused, because the
  organization and user must match whoever is signed in.
- **The setup download is checked.** The file is applied only when its SHA-256 equals the signed one, so
  a changed file, or a file from somewhere else, is never applied.
- **The honest limit.** The add-on runs on the shop's own PC, and code on someone's PC can be changed by a
  determined person to skip the check. The lock keeps honest use honest; it is not the real protection.
  The real protection is that orders, proofs, documents and uploads happen on DeepCarve's side and need an
  active DeepCarve account there. The site should keep checking the subscription on its own API calls.

## Turning our side on

Turning our side on takes three steps, all in `src\Shared\Subscription.cs` (in the add-on's code, not in
any settings file, the registry or `tools.json`, so a user cannot turn the lock off by editing a file).

Before you start, check on the site that:

- a paid-up shop gets `"active": true` with the right `orgId` and `userId`;
- an unpaid shop gets `"active": false`;
- `setup.sha256` matches the hosted file (for example `sha256sum shop.dcsetup` or
  `Get-FileHash shop.dcsetup -Algorithm SHA256`, written in lowercase);
- the setup address starts with `https://api.deepcarve.online/`.

Then:

1. Put DeepCarve's **public key** (modulus and exponent) into the built-in key. With `Enforced = true` and
   no key, every DeepCarve tool stays locked, so always put the key in first.
2. Change the constant `Subscription.Enforced` from `false` to `true`.
3. Point the add-on at the endpoint the site chose (see above): that means editing `LicenseApiPath`
   (now `/addon/license`, added to `https://api.deepcarve.online/v1`) or `SessionField` (now
   `addonLicense`, the field in the `/api/auth/session` answer). Rebuild, run `tools\check-build.ps1`
   (its self-tests sign test answers with a throw-away key and check every case; with the lock on they also
   check that the built-in key is there and at least 2048 bits), and ship a new setup.

To turn it off again, set `Enforced` back to `false` and rebuild. Users' drawings and settings are never
changed by turning it on or off.
