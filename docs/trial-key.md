# DeepCarve trial key: what the website and the desktop tool agree on

Written 2026-12-11. The website (deepcarve.design) and DeepCarve for CorelDRAW (its Trial edition, docs\Trial-Merge.md)
both follow this page. Change it here first, then on both sides.

## In shop words

1. A person registers on deepcarve.design (name, company, email, phone, state, password) and proves their
   phone with a text code (sign-up only).
2. The first time they download either install, the website gives them a **trial key**, like
   `DCT-7K3P-9QXM-2HFD`. It is shown on their account page. Their 30 days start then.
3. DeepCarve asks for that key the first time it runs. It sends the key to the website, which answers with a
   **signed trial answer** good until the 30 days end. DeepCarve keeps that answer, so it works offline.
4. Every so often DeepCarve checks in again (this is how the dashboard knows who is using it, and how a key
   can be stopped early).
5. After the 30 days DeepCarve needs an active deepcarve.online subscription (the signed answer already
   described in `docs\DeepCarve_Subscription_And_Setup.md` in the DeepCarve repo).

## The key people type

`DCT-` and three groups of four letters/digits from `23456789ABCDEFGHJKMNPQRSTVWXYZ` (no 0/O, 1/I/L, U).
DeepCarve should accept it in any case, with or without dashes or spaces, and send it as upper case with
dashes.

## Asking the website: activate / check in

```
POST https://deepcarve.design/api/license/activate
Content-Type: application/json

{
  "key": "DCT-7K3P-9QXM-2HFD",
  "machineId": "<stable id for this PC, see below>",
  "machineName": "SHOP-PC-2",
  "appVersion": "0.1.12",
  "corelVersion": "27.0"
}
```

The same call is used the first time (activate) and later (check in). `machineName`, `appVersion` and
`corelVersion` are optional and only shown on the dashboard.

`machineId`: SHA-256 (64 lowercase hex) of something stable on the PC, for example the Windows
`MachineGuid` plus a fixed text like `deepcarve-trial`. Never send the raw MachineGuid, user names, emails or
file paths.

Answers:

| Status | Body | What DeepCarve does |
|---|---|---|
| `200` | `{ "payload": "...", "signature": "..." }` | Check the signature, keep the answer, unlock. |
| `403` | `{ "error": "expired" }` | The 30 days are over: ask for a deepcarve.online sign-in. |
| `403` | `{ "error": "revoked" }` | The key was stopped by DeepCarve: same as expired. |
| `403` | `{ "error": "too_many_computers" }` | The key is already used on the allowed number of PCs. Say so and give the support number. |
| `404` | `{ "error": "unknown_key" }` | "That key was not found. Check it on your deepcarve.design account page." |
| `400` | `{ "error": "bad_request" }` | A bug on our side; show the support number. |
| `429` | `{ "error": "slow_down" }` | Try again later; keep the old answer meanwhile. (The website allows 30 check-ins per key and PC per hour.) |
| `500` | `{ "error": "server_error" }` | Same as no internet: keep the kept answer. |
| anything else / no internet | | Keep using the kept answer until it runs out. |

## The signed trial answer

Same shape and same signing as the deepcarve.online signed answer, so the add-on's existing check code can be
reused. Two fields; `payload` is a **string** holding JSON:

```json
{
  "payload": "{\"format\":1,\"kind\":\"trial\",\"licenseKey\":\"DCT-7K3P-9QXM-2HFD\",\"machineId\":\"9f86...\",\"subscription\":{\"active\":true,\"ends\":\"2027-01-10T15:04:05Z\"},\"offlineDays\":7,\"issued\":\"2026-12-11T15:04:05Z\",\"expires\":\"2026-12-18T15:04:05Z\"}",
  "signature": "kZ3x...base64...Q=="
}
```

| Field | Meaning |
|---|---|
| `format` | `1`. |
| `kind` | Always `"trial"` here. DeepCarve must refuse a trial answer whose `kind` is not `"trial"`. |
| `licenseKey` | The key it was asked for. DeepCarve checks it matches the key it holds. |
| `machineId` | The machine id it was asked for. DeepCarve checks it matches this PC, so an answer copied to another PC does not work there. |
| `subscription.active` | `true` while the trial runs. |
| `subscription.ends` | When the 30 days end (UTC). DeepCarve treats a past `ends` as not active, whatever `active` says. |
| `offlineDays` | How long the answer is good without checking in. |
| `issued` | When the website made it (UTC). |
| `expires` | When this answer stops being good: `issued + offlineDays`, but never later than `subscription.ends`. |

Times are UTC like `2026-12-11T15:04:05Z`. Nothing personal (name, email, phone) is in the payload.

**Signing:** RSA 2048, SHA-256, PKCS#1 v1.5 (`RS256`), over the exact UTF-8 bytes of the `payload` string,
`signature` in standard base64.

**The trial key pair is its own pair, not deepcarve.online's.** The private key stays only in the website's
settings (`TRIAL_SIGNING_KEY`). DeepCarve holds the public key as modulus and exponent in base64;
`npm run key:public` in the website folder prints them. A new pair needs a new DeepCarve release.

## When DeepCarve checks in

- On the first run with a key (activate).
- After that, at most once every 6 hours while CorelDRAW is open, and at start-up when the kept answer is
  more than 6 hours old. Never on a tool run.
- If the website cannot be reached, the kept answer is used until its `expires`.

## What the website records

Per key: who it belongs to, when it was made, when it ends, each PC that used it (machine id, PC name, app
version, CorelDRAW version, first and last check-in, IP). The dashboard shows keys ending soon and who is using
them. Default: 1 PC per key (`TRIAL_MAX_MACHINES`; the owner's answer below).

## Owner's answers, 2026-12-11 (add-on side)

These change or add to the page above. The website side must follow them too.

- **One computer per key.** "keys can only be used by one computer". The website's default must be **1**, not 2.
  A second PC gets `403 too_many_computers`; the add-on says so with the support line.
- **machineId** (tied to the network card, as the owner asked): SHA-256, 64 lowercase hex, of
  `deepcarve-trial|<MachineGuid, lower case>|<MAC of the PC's own network card, upper-case hex>`.
  The MAC is the lowest address of the non-virtual Ethernet / Wi-Fi cards, skipping made-up (locally administered)
  addresses. Only the hash is sent. A new network card gives a new id: the dashboard then has to reset the key.
- **Check-in at every CorelDRAW start** (the owner wants the IP logged each time the tool is opened), plus every
  6 hours while CorelDRAW is open. Never on a tool run. The website's rate limit must allow this.
- **Support line** in every message that needs it: 330 222 8060, support@deepcarve.online.
- **A deepcarve.online sign-in counts as an active subscription**: inactive accounts can't sign in there, so a
  sign-in deepcarve.online confirms is enough.
- **Revoke** from the DeepCarve admin dashboard answers `403 { "error": "revoked" }`; the add-on treats it exactly
  like `expired`.

## Installer trial start

**The website's code is the contract** (checked 2026-12-11 against deepcarve.design `lib\trial.js`, `lib\handler.js`,
`lib\keys.js`, `lib\services.js`, `lib\config.js`, `test\trial.test.js`). The add-on side is built and tested against a
made-up site on 127.0.0.1 that answers exactly as that code does (`src\Licensing\TrialSignupSelfTest.cs`); it has not
been run against the deployed site (no text message sent, the real HubSpot form never submitted). Owner, 2026-12-11:
"It should assign a key from the deepcarve.design site when the welcome launches, if a key can not be assigned the
download can not start ... after filling out the form the phone number they entered should go to twillo to send a code
to, and the code from twillo should then authenticate the phone number from the form with a 4 digit number, if the
phone number can not recieve a test then they should be allowed to go back and set a new phone number that will also be
added to hubspot ... We will keep count on deepcarve.design."

The registration setup (`dist\DeepCarveSetup-Trial-Register.exe`) after the HubSpot form: **Check your phone number**
(first name, last name, company, email and phone from the form when HubSpot hands them over, else typed there) ->
**Send code** -> the code (4 digits asked of Twilio; setup takes 4 to 10, as the website does) -> the key and its signed answer -> download -> install -> the key and answer are
written to `Documents\DeepCarve\License\trial.json` (the add-on then never asks for a key). **Send a new code** (the same
number) and **Use a different number** are on the code step. If no key can be had, **nothing is downloaded** and the
help screen says "Contact DeepCarve: 330 222 8060, support@deepcarve.online" with Try again and Close.

The address and the three paths are in one place: `TrialSite` in `src\Licensing\TrialStart.cs`. Base
`https://deepcarve.design`. A test server can be given with `--trial-site <url>`, taken only when it is on the PC
itself (localhost, 127.0.0.1, ::1). Setup holds **no Twilio and no HubSpot credentials**: the website sends the text
and updates HubSpot.

Every route takes `POST` with a JSON object and answers JSON with `Cache-Control: no-store`. Any other method: `405
{ "error": "bad_request" }`; a body that is not a JSON object: `400 { "error": "bad_request" }`; anything that throws
inside the site: `500 { "error": "server_error" }`.

```
POST {base}/api/trial/start
{ "firstName": "...", "lastName": "...", "company": "...", "email": "...", "phone": "330 555 0100",
  "machineId": "<64 lowercase hex>", "appVersion": "0.1.12" }
-> 200 { "requestId": "<uuid>" }       a code was texted (Twilio Verify); the HubSpot contact (by email) gets
                                       this phone on EVERY /start
-> 403 { "error": "closed" }           TRIAL_CLOSED=1                          setup: help screen
-> 400 { "error": "bad_request" }      no first or last name, an email that is not one, machineId not ^[0-9a-f]{64}$
                                                                               setup: help screen (a bug on our side)
-> 400 { "error": "phone_invalid" }    not a number (rule below), or Twilio refused it   setup: "That phone number was
                                                                               not accepted ..." (can change the number)
-> 400 { "error": "sms_failed" }       Twilio could not send                   setup: "A text message could not be
                                                                               sent ..." (can change the number)
-> 429 { "error": "too_many_codes" }   3 codes per number per hour, 10 per IP per hour, 6 per PC per day (one
                                       answer for all three)   setup: "Too many codes were sent for now (to this
                                       number, or from this computer or internet connection) ..." with the support
                                       line; it does not promise that a different number helps

POST {base}/api/trial/verify
{ "requestId": "...", "code": "4821" }
-> 200 { "key": "DCT-....", "payload": "<signed trial answer, as /api/license/activate>", "signature": "<base64>",
         "download": { "url": "https://...", "sha256": "<64 hex>" | null, "version": "0.1.13" } | null }
-> 403 { "error": "wrong_code", "triesLeft": 2 }   setup: "That code is not right. 2 tries left ..." (type it again)
-> 400 { "error": "wrong_code", "triesLeft": n }   a code that is not 4-10 digits (setup never sends one: it takes the
                                                   same 4-10 digits; the length is the Twilio Verify service's setting)
-> 403 { "error": "wrong_code", "triesLeft": 0 }   after 3 wrong tries, to EVERY code, also the right one: setup stops
                                                   sending codes and says "Press Send a new code" (/phone, same number)
-> 410 { "error": "expired_code" }   the code is over 10 minutes old (or no such request): "That code has run out
                                     (a code lasts 10 minutes). Press Send a new code ..."
-> 403 { "error": "trial_used" }     this PC (machineId) already had a trial that ended or was revoked: help screen
                                     with its own words ("This computer already had its 30-day DeepCarve trial ..."),
                                     no second 30 days, nothing downloaded
-> 500 { "error": "server_error" }   help screen

POST {base}/api/trial/phone                Send a new code (same number) and Use a different number
{ "requestId": "...", "phone": "330 555 0142" }
-> 200 { "requestId": "<the SAME id>" }    a new code was texted; tries back to 3; HubSpot contact gets the number
-> 404 { "error": "expired_code" }         the request is over a day old, already verified, or unknown: setup starts
                                           a new request through /start with the same details and this number
-> 429 { "error": "too_many_codes" }      3 /phone calls per request a day ("phone-change"; every Send a new code to
                                           the same number counts, and it is counted before the text is sent), or
                                           the /start limits: setup then starts a new request through /start once
                                           (no phone-change count there), and says the /start answer if that fails
                                           too, keeping the request it had (a code already texted can still be typed)
-> 403 closed / 400 phone_invalid / 400 sms_failed
-> 500 { "error": "server_error" }         help screen
```

A 3xx, no internet, or an answer setup can't read: the help screen, nothing downloaded. **No redirects**: setup does not
follow a redirect on these calls. They must answer at exactly `https://deepcarve.design/api/trial/...`: no move to
`www.`, no added or removed trailing slash.

**Phone numbers** are read as the website reads them (`normalizePhone`; setup checks the same rule before sending, in
`TrialContact.NormalizePhone`): with a leading `+`, every digit after it; else 10 digits are a US number (`+1`), 11
digits starting with 1 too; then it must be `+`, a first digit 1-9 and 8 to 15 digits. Setup sends what was typed
(trimmed); the website stores the E.164 form.

**Keys** are read as the website reads them (`normalizeKey`; `TrialKey.Normalize`): upper case, every dash and white
space taken out, a leading `DCT` taken off, then exactly 12 of `23456789ABCDEFGHJKMNPQRSTVWXYZ`, sent as
`DCT-XXXX-XXXX-XXXX`.

**A new number after a failed first /start**: when the first `/start` ends in `sms_failed`, `phone_invalid` or
`too_many_codes` there is no `requestId` yet, so the edited number goes out as a new `/start` (not `/phone`). `/start`
updates the HubSpot contact's phone every time, so the owner's "a new phone number that will also be added to hubspot"
holds on both paths.

What the website does on `verify` (code): the PC's existing key if its trial still runs (same PC, any email), else
`trial_used` if it ended or was revoked, else a new key, 30 days, **bound to this PC** (the PC is recorded against the
key, so its first `/api/license/activate` is not `too_many_computers`). One PC per key (`TRIAL_MAX_MACHINES`, default 1).
`/api/license/activate` allows 30 check-ins per key and PC per hour before `429 slow_down`, and logs the IP of each.

What the add-on side does with the answer:

- `payload` and `signature` are checked the moment `verify` answers, **before the download starts**
  (`TrialSignup.VerifyAsync` -> `TrialStore.Verify`: the trial public key, kind `trial`, the key, this PC's
  machineId). An answer that fails any of these is refused: no key, the help screen, nothing downloaded. After the
  install they are kept with the same check as the add-on's (`TrialStore.Accept`). Without the trial public key built
  in (the gate is off) there is nothing to check with: only the key is kept and the add-on activates it at its first
  start.
- `download` is optional. Setup uses it only when it is complete: an https link, a 64-hex SHA-256, a `size` above 0 and
  a version; it then downloads that file instead of the newest trial release and checks size and SHA-256 before
  anything is installed. The website gives `null` when GitHub can't be reached, it has no token, or there is no
  `trial-v` release with `DeepCarveSetup-Trial.exe`; and today it gives no `size` and `sha256: null` when GitHub has no
  digest. Then setup downloads the newest `trial-v` release itself (release-trial.json gives size and SHA-256); a
  setup built without its download key has nothing of its own, so: the help screen ("The trial key was given, but
  deepcarve.design gave no download ...").
- `download.url` may redirect (GitHub's asset links do): setup follows at most 5 redirects, each only to an https
  address. It sends no key or cookie with it. The website's link is GitHub's signed asset address, which runs out within
  minutes: **Try again** after a failed download (the key kept in this run) uses setup's own download when it has one,
  not the same link again.
- Whichever way the download comes, it is installed only when its files carry the trial gate
  `DeepCarve/DeepCarveLicense.dll`. `download` sits outside the signed payload, so a link to a Full build is deleted
  after the download, nothing is installed, and the help screen shows.

### What the website still lacks (checked against its code, 2026-12-11)

- **`download.size`**: `lib\services.js` `trialDownload` returns `{ url, sha256, version }`. Add the GitHub asset's
  `size` (`a.size`), or setup never uses the link (it falls back to its own download). `sha256` is null for assets
  without a GitHub digest; such a link can't be used either. Also: it returns null at the first release with no
  `Location` instead of trying the next, picks by `published_at` (setup's own download picks by version and also needs
  `release-trial.json`), and asks GitHub on every `/verify` for a link setup can't use today.
- **The code length**: setup and the website take 4 to 10 digits, but how many Twilio texts is the Verify service's
  setting (the website's README asks for 4; Twilio's default is 6). Check the production service before going live:
  the setup's words and the owner's "4 digit number" assume 4.
- **`/phone`'s change count** (`phone-change:<id>`, 3 a day) counts every Send a new code to the same number, and is
  counted before the text is sent (a failed send still uses one). Setup now goes on through `/start` after that 429,
  but the site would read better counting only real number changes, and only sent ones.
- **The trial public key** (not the website's gap, a release blocker): `src\Licensing\TrialPublicKey.cs` is empty
  until the owner pastes `npm run key:public` (from the production `TRIAL_SIGNING_KEY`); until then setup and the
  add-on check no signed answer. `tools\publish-release.ps1` refuses a Trial release without it.
- **The deployment's domains**: the code has no redirects, but `deepcarve.design` must be the primary domain in Vercel
  (www redirecting to it, never the other way), or every call is a 3xx and setup shows the help screen.
- **Its own copy of this page** (`docs\trial-key.md` in the website folder) still says "Default: 2 PCs per key" and has
  no installer section; its code says 1 (`lib\config.js`).
- Optional: `/start` texts a code before it knows the PC already had its trial; `trial_used` comes only at `verify`.
  Answering `403 trial_used` from `/start` would save a text message (setup already shows the help screen for it there).
- Optional: `/verify` does not look at `TRIAL_CLOSED`, so a request started before closing still gets a key.

Done on the website (were asked, now in its code): HubSpot phone on every `/start` and `/phone`; the PC proven at
`verify` is recorded against the key (counts as activated); one PC per key by default; no redirects in the routes
(405 for a non-POST); `server_error` for a crash.
