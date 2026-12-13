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
POST https://download.deepcarve.design/api/license/activate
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
| `429` | `{ "error": "slow_down", "retryAfter": 1200 }` | Keep the kept answer; no check-in before `retryAfter` seconds have passed, not even the one at CorelDRAW's start (and never sooner than the 6-hour schedule). (The website allows 30 check-ins per key and PC per hour.) |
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
| `subscription.ends` | When the 30 days end (UTC). DeepCarve treats a past `ends` (by the PC clock) as not active, whatever `active` says: the trial ends and the files are removed on day 30, with or without internet, also after the kept answer ran out (only a PC clock that was over a day ahead of `issued` when the answer came in just locks). |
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

**The website's code is the contract** (checked again 2026-12-11, evening, against deepcarve.design `lib\trial.js`, `lib\handler.js`,
`lib\keys.js`, `lib\services.js`, `lib\config.js`, `test\trial.test.js`, after its change: `download` with size and sha256,
`limit`/`retryAfter` on 429, number changes counted only for a new number, `trial_used` at `/start`, `closed` at `/verify`,
`server_error` for Twilio trouble). The add-on side is built and tested against a
made-up site on 127.0.0.1 that answers exactly as that code does (`src\Licensing\TrialSignupSelfTest.cs`); it has not
been run against the deployed site (no text message sent, no lead made). Owner, 2026-12-11:
"It should assign a key from the deepcarve.design site when the welcome launches, if a key can not be assigned the
download can not start ... after filling out the form the phone number they entered should go to twillo to send a code
to, and the code from twillo should then authenticate the phone number from the form with a 4 digit number, if the
phone number can not recieve a test then they should be allowed to go back and set a new phone number that will also be
added to hubspot ... We will keep count on deepcarve.design."

The registration setup (`dist\DeepCarveSetup-Trial-Register.exe`), owner 2026-12-12: **its own form** (no HubSpot form,
script or page anywhere in the Trial or registration build; WebView2 only plays the intro animation, the still welcome
without it). **Register your copy of DeepCarve**, under the DeepCarve header and the step bar Register -> Download ->
Install -> Done, in setup's own window (WinForms: Tab order, Enter sends, the words under each box that is not right):

| Box | Rule (the website's, lib\trial.js `start`) | Box holds at most |
|---|---|---|
| First name * | required, trimmed, cut to 100 | 100 |
| Last name * | required, trimmed, cut to 100 | 100 |
| Company (optional) | trimmed, cut to 200 | 200 |
| Email * | trimmed, cut to 254, lower case, `/^[^\s@]+@[^\s@]+\.[^\s@]+$/` | 254 |
| Mobile phone * | `+` and 8-15 digits (first not 0), or 10 digits (-> `+1`), or 11 starting with 1; else `phone_invalid` | 40 |

`machineId`: 64 lowercase hex; `appVersion`: at most 40 characters. **Send code** checks the boxes first (nothing is
sent while one is not right) and then calls `POST /api/trial/start` directly: the website makes the lead itself
(server side; setup talks only to download.deepcarve.design). Then **Check your phone** -> the code (4 digits asked of Twilio; setup takes 4 to 10, as the website does) -> the key and its signed answer -> download
(**only** the website's `download` link: this setup carries no download key) -> install -> the key and answer are
written to `Documents\DeepCarve\License\trial.json` (the add-on then never asks for a key). **Send a new code** (the same
number) and **Use a different number** are on the code step. If no key can be had, **nothing is downloaded** and the
help screen says "Contact DeepCarve: 330 222 8060, support@deepcarve.online" with Try again and Close.

The address and the three paths are in one place: `TrialSite` in `src\Licensing\TrialStart.cs`. Base
`https://download.deepcarve.design` (live since 2026-12-11; the API answers there with no redirect). A test server can be given with `--trial-site <url>`, taken only when it is on the PC
itself (localhost, 127.0.0.1, ::1). Setup holds **no Twilio and no CRM credentials**: the website sends the text
and keeps the lead. The hosts every Trial build may name are pinned (`tools\check-hosts.ps1`, below).

**The key is reserved as the launcher opens** (owner, 2026-12-12, saved memory trial-launch-key-binding): before the form,
while the welcome film plays, the registration setup calls `/api/trial/open` with this PC's id (and its system-drive
serial). A key is reserved and the machine recorded **then**, so the same computer trying again later from another place
with other details is still recognised and sent to support. **Get started** (and so the form) waits for a reserved key: no
key, no form, nothing downloaded. A block or a closed trial is the "not available" screen (Close only); anything else is
the help/contact screen, whose **Try again** re-runs `/open`.

```
POST {base}/api/trial/open                     reserve this PC's key as the launcher opens, before the form
{ "machineId": "<64 lowercase hex>", "diskSerial": "<the system drive's serial, normalised, or \"\">", "appVersion": "0.1.12" }
-> 200 { "status": "ok", "reserved": true, "openId": "<id>" }   a key is reserved; Get started opens the form; /verify
                                                    returns the reserved key. /start, /phone, /verify are unchanged
-> 403 { "error": "blocked", "status": "blocked" }   the block list (this PC, recorded at open): the "not available"
                                                    screen, Close only, nothing downloaded, never why
-> 403 { "error": "closed" }       TRIAL_CLOSED=1: the same "not available" / closed screen, no form
-> 400 { "error": "bad_request" }  the help/contact screen (the download could not start)
-> 429 { "error": "slow_down", "retryAfter": <seconds> }   setup waits retryAfter (capped at 10 s while the film plays),
                                                    then tries once more; still slow: the help screen
-> no answer / a timeout / 5xx / an answer setup can't use   the download can't start: the help/contact screen with Try
                                                    again; the form never opens without a reserved key
```

`diskSerial`: the physical serial of the drive holding `%SystemDrive%` (the OS volume mapped to its partition, then to
`Win32_DiskDrive.SerialNumber`, through WMI/CIM; **not** the volume serial), with all whitespace taken out, upper-cased and
cut to 128; junk/filler (empty, under 4 characters, no letters or digits, one character over and over like `0000`/`FFFF`,
or a placeholder like `NONE` / `NULL` / `N/A` / `UNKNOWN` / `Default string` / `To Be Filled By O.E.M.` / `0123456789`) is
sent as `""`. Only the registration setup sends it, and only at `/open` (`src\Licensing\DiskSerial.cs`, beside MachineId).
`machineId` is exactly as `/start` (the existing formula in `src\Licensing\MachineId.cs`, unchanged). It survives a reinstall
of Windows (a new MachineGuid) and a new network card (a new MAC), the two things `machineId` is tied to.

Every route takes `POST` with a JSON object and answers JSON with `Cache-Control: no-store`. Any other method: `405
{ "error": "bad_request" }`; a body that is not a JSON object: `400 { "error": "bad_request" }`; anything that throws
inside the site: `500 { "error": "server_error" }`.

```
POST {base}/api/trial/start
{ "firstName": "...", "lastName": "...", "company": "...", "email": "...", "phone": "330 555 0100",
  "machineId": "<64 lowercase hex>", "appVersion": "0.1.12" }
-> 200 { "requestId": "<uuid>" }       a code was texted (Twilio Verify); the website keeps the lead on EVERY /start
-> 403 { "error": "closed" }           TRIAL_CLOSED=1                          setup: help screen
-> 400 { "error": "bad_request" }      no first or last name, an email that is not one, machineId not ^[0-9a-f]{64}$
                                                                               setup: help screen (a bug on our side)
-> 403 { "error": "not_available" }    the block list (below), or a PC it flagged; after the lead, before phone_invalid
                                       and any text     setup: "not available" screen, Close only, nothing downloaded
-> 400 { "error": "phone_invalid" }    not a number (rule below), or Twilio refused it   setup: "That phone number was
                                                                               not accepted ..." (can change the number)
-> 403 { "error": "trial_used" }       this PC (machineId) already had a trial that ended or was revoked; answered
                                       BEFORE any text is sent   setup: help screen with its own words ("This computer
                                       already had its 30-day DeepCarve trial ..."), nothing downloaded
-> 400 { "error": "sms_failed" }       Twilio could not send                   setup: "A text message could not be
                                                                               sent ..." (can change the number)
-> 429 { "error": "too_many_codes", "limit": "phone" | "ip" | "computer" | "twilio", "retryAfter": <seconds> }
                                       3 codes per number per hour, 10 per IP per hour, 6 per PC per day (every
                                       attempt counts); twilio: Twilio's own limit, retryAfter 600
                                       setup: see "Too many codes" below

POST {base}/api/trial/verify
{ "requestId": "...", "code": "4821" }
-> 200 { "key": "DCT-....", "payload": "<signed trial answer, as /api/license/activate>", "signature": "<base64>",
         "download": { "url": "https://...", "sha256": "<64 lowercase hex>", "size": <bytes>, "version": "0.1.13" } | null }
                                   download: the newest trial-v release BY VERSION whose DeepCarveSetup-Trial.exe has a
                                   GitHub sha256 digest, a size and a working link (releases without them are skipped);
                                   null when none qualifies. GitHub is asked only after the code was proven.
-> 403 { "error": "wrong_code", "triesLeft": 2 }   only a real wrong code (Twilio said "not this code"): setup: "That
                                                   code is not right. 2 tries left ..." (type it again)
-> 400 { "error": "wrong_code", "triesLeft": n }   a code that is not 4-10 digits (setup never sends one: it takes the
                                                   same 4-10 digits; the length is the Twilio Verify service's setting)
-> 403 { "error": "wrong_code", "triesLeft": 0 }   after 3 wrong tries, to EVERY code, also the right one: setup stops
                                                   sending codes and says "Press Send a new code" (/phone, same number)
-> 410 { "error": "expired_code" }   the code is over 10 minutes old, no such request, or Twilio no longer knows the code
                                     (its 404): "That code has run out (a code lasts 10 minutes). Press Send a new code ..."
-> 403 { "error": "not_available" }  the block list checked again (after closed and expired_code, before the code): no key
-> 403 { "error": "trial_used" }     this PC's trial ended or was revoked since /start: help screen, as above
-> 403 { "error": "closed" }         TRIAL_CLOSED=1 (also for a request started before closing): help screen, no key
-> 500 { "error": "server_error" }   Twilio or network trouble while checking the code: NO try is used. setup: "deepcarve.design
                                     could not check the code just now (no try was used). Press Confirm to try again ..."
                                     (the code screen stays, with the support line)

POST {base}/api/trial/phone                Send a new code (same number) and Use a different number
{ "requestId": "...", "phone": "330 555 0142" }
-> 200 { "requestId": "<the SAME id>" }    a new code was texted; tries back to 3; a NEW number goes to the lead
                                           (the same number again does not)
-> 403 { "error": "not_available" }        the new number (or the request) on the block list, after phone_invalid
-> 404 { "error": "expired_code" }         the request is over a day old, already verified, or unknown: setup starts
                                           a new request through /start with the same details and this number
-> 429 { "error": "too_many_codes", "limit": "phone_changes", "retryAfter": <seconds> }
                                           a NEW number: 3 a day per request, counted after a code was sent to it;
                                           sending again to the SAME number counts only under the code limits below
-> 429 too_many_codes (phone / ip / computer / twilio, as /start)
-> 403 closed / 400 phone_invalid / 400 sms_failed
-> 500 { "error": "server_error" }         help screen
```

**Too many codes** (`429 too_many_codes`): setup reads `limit` and `retryAfter`. With a `retryAfter` of up to an hour
the person stays on the phone check, which says "Too many codes were sent. Try again in N minutes." (N rounded up),
counting down, and holds back **Send a new code** until `retryAfter` has passed (a code already texted can always be
typed: a wait answered to **Use a different number** goes back to the code step with the number the code went to).
No code is asked of the website meanwhile. `phone_changes` (review 2026-12-11) is never the help screen, whatever its
`retryAfter` (usually most of a day): the code step stays with the old number, only a new number is held back, and
it says "You've changed the number too many times today. A different number can be used in N hours (or minutes). The
code already sent can still be typed, or press Send a new code for the same number." With no `retryAfter`, or one over
an hour (any other limit): the help screen
("Too many codes were sent, so no new code can be sent for now ... Contact DeepCarve: 330 222 8060,
support@deepcarve.online"). Setup no longer works around `/phone`'s count through `/start`: the website now counts only
real number changes.

A 3xx, no internet, or an answer setup can't read: the help screen, nothing downloaded. **No redirects**: setup does not
follow a redirect on these calls. They must answer at exactly `https://download.deepcarve.design/api/trial/...`: no
move to another host, no added or removed trailing slash.

**Phone numbers** are read as the website reads them (`normalizePhone`; setup checks the same rule before sending, in
`TrialContact.NormalizePhone`): with a leading `+`, every digit after it; else 10 digits are a US number (`+1`), 11
digits starting with 1 too; then it must be `+`, a first digit 1-9 and 8 to 15 digits. Setup sends what was typed
(trimmed); the website stores the E.164 form.

**Keys** are read as the website reads them (`normalizeKey`; `TrialKey.Normalize`): upper case, every dash and white
space taken out, a leading `DCT` taken off, then exactly 12 of `23456789ABCDEFGHJKMNPQRSTVWXYZ`, sent as
`DCT-XXXX-XXXX-XXXX`.

**A new number after a failed first /start**: when the first `/start` ends in `sms_failed`, `phone_invalid` or
`too_many_codes` there is no `requestId` yet, so the edited number goes out as a new `/start` (not `/phone`). The
website updates the lead's phone on every `/start` and on `/phone` for a new number, so the owner's "a new phone
number that will also be added" holds on both paths (the website does it; setup sends nothing anywhere else).

### The block list (owner, 2026-12-12)

The website refuses these with `403 { "error": "not_available" }` at `/start`, `/phone`, `/verify` and
`/api/trial/update` (and `403 { "error": "blocked" }` at `/api/trial/open`, where setup has no form details yet, only this
PC), and flags the PC (every later try from it is refused too, until an admin clears it):

- a phone number starting `+1307`;
- an email whose domain is `memorialdesigner.com` or one of its subdomains;
- the name Cameron Moore (first and last name, trimmed, spaces collapsed, any case);
- a caller in Wyoming (the website's rule alone: setup cannot see a place).

Setup checks the first three itself before sending (`TrialBlock` in `src\Licensing\TrialStart.cs`), but **still
calls `/start`** (the website keeps the lead and flags the PC) and then shows the same screen whatever the answer;
it never shows the phone check for them. A new number on the list at **Use a different number** still goes to
`/phone`, then the same screen. The screen (`RegisterScreen.NotAvailable`, under Register in the step bar):

> The DeepCarve trial install is not available. Please contact DeepCarve support at 330-222-8060 or support@deepcarve.online.

No download, no Try again: Close only. Neither setup nor the website ever says which rule matched. In the Trial
add-on, `not_available` from `/api/trial/update` is Settings' "No update is available for this install." (nothing is
removed, the lock does not change).

What the website does on `verify` (code): the PC's existing key if its trial still runs (same PC, any email), else
`trial_used` if it ended or was revoked, else a new key, 30 days, **bound to this PC** (the PC is recorded against the
key, so its first `/api/license/activate` is not `too_many_computers`). One PC per key (`TRIAL_MAX_MACHINES`, default 1).
`/api/license/activate` allows 30 check-ins per key and PC per hour before `429 slow_down`, and logs the IP of each.

What the add-on side does with the answer:

- `payload` and `signature` are checked the moment `verify` answers, **before the download starts**
  (`TrialSignup.VerifyAsync` -> `TrialStore.Verify`: the trial public key, kind `trial`, the key, this PC's
  machineId). An answer that fails any of these is refused: no key, the help screen, nothing downloaded. After the
  install they are kept with the same check as the add-on's (`TrialStore.Accept`). The trial public key is built in
  (2026-12-11), so every answer is checked; only a build with that key emptied would keep just the key (the add-on
  would activate it at its first start).
- `download` is the **only** download of the registration setup (it carries no download key: `make-setup.ps1 -Register`
  builds it without one and `tools\check-no-key.ps1` checks the built file). Setup uses it only when it is complete: an https
  link, a 64-hex SHA-256, a `size` above 0 and a version; it checks size and SHA-256 before anything is installed (a file that
  does not match is deleted). `download: null` (no `trial-v` release with `DeepCarveSetup-Trial.exe`, a digest and a size,
  no GitHub token, GitHub not reached), or a link setup can't use: the help screen ("The trial key was given, but
  deepcarve.design has no download ready ..."), nothing downloaded. A download that fails or does not match: the help
  screen too, with the support line; its **Try again** goes back to the phone check (a new code), which gets a fresh link.
- `download.url` may redirect (GitHub's asset links do): setup follows at most 5 redirects, each only to an https
  address. It sends no key or cookie with it. The website's link is GitHub's signed asset address, which runs out within
  minutes, so it is never kept for later.
- The download is installed only when its files carry the trial gate
  `DeepCarve/DeepCarveLicense.dll`. `download` sits outside the signed payload, so a link to a Full build is deleted
  after the download, nothing is installed, and the help screen shows.

### What the website still lacks (checked against its code, 2026-12-11, evening)

- **The code length**: setup and the website take 4 to 10 digits, but how many Twilio texts is the Verify service's
  setting (the website's README asks for 4; Twilio's default is 6). Check the production service before going live:
  the owner's "4 digit number" assumes 4.
- **The trial public key** (not the website's gap): **built in** since 2026-12-11. `src\Licensing\TrialPublicKey.cs`
  holds deepcarve.design's trial public key (from `npm run key:public`, checked against the production
  `TRIAL_SIGNING_KEY`), so setup and the add-on check every signed answer and Trial builds lock after the 30 days.
  Code only: not yet tried in CorelDRAW. `tools\publish-release.ps1` still refuses a Trial release without it. The
  self-tests never use it: they sign with a throw-away key (`TrialPublicKey.UseForTest`).
- **A trial release**: no `trial-v` release with `DeepCarveSetup-Trial.exe` is published, so `download` is `null` today and
  the registration setup ends on the help screen after the key. The release's asset must have GitHub's `sha256` digest
  (GitHub adds it to new uploads) and a size, or the website skips it. `tools\publish-release.ps1 -Edition Trial` now
  publishes one (with the owner's `-Approved` each time), carrying `DeepCarveSetup-Trial.exe` and the registration setup
  as `DeepCarveRegister.exe`, the file https://download.deepcarve.design/ hands the public (`docs\Trial-Merge.md`).
- **The deployment's domains**: the code has no redirects: `download.deepcarve.design` must answer the API itself, or
  every call is a 3xx and setup shows the help screen.
- **Its own copy of this page** (`docs\trial-key.md` in the website folder) is the older text of this page (it still says
  /phone counts every resend, `download` without `size`, 429 without `limit`/`retryAfter`); bring it up to this one.
- `/verify` answers `410 expired_code` (not 404) when Twilio no longer knows the code (`check` -> 'expired'); setup reads 410
  and 404 alike, so either is fine.

Done on the website (were asked, now in its code): the two calls that replace the GitHub key (`/api/trial/update`,
`/api/full/restore`, below, live 2026-12-12); the block list and `not_available`; the lead's phone on every `/start` and on `/phone` for a new number; the
PC proven at `verify` is recorded against the key (counts as activated); one PC per key by default; no redirects in the
routes (405 for a non-POST); `server_error` for a crash and for Twilio trouble on `verify` (no try used); `download` with
`size` and `sha256`, picked by version, skipping releases without a digest, a size or a link; `limit` and `retryAfter` on
`429 too_many_codes` and `retryAfter` on `429 slow_down`; number changes counted only for a new number, after a sent code;
`trial_used` at `/start` before any text; `closed` at `/verify`.

## Updates and restore

Owner, 2026-12-12: take the GitHub update key out of the Trial edition. `DeepCarveSetup-Trial.exe` goes to anyone who
registers, and the key built into it read the whole private releases repo, the Full edition too. So no Trial file holds
a GitHub key any more (not the setup, not a file in its payload, not `DeepCarveRegister.exe`), and the Trial add-on's
updates and the restore after a paid sign-in come from the website. The Full edition is unchanged (its key, its GitHub
updates).

**Live on the website** (deepcarve.design `lib\trial.js` `update()` and `restore()`, 2026-12-12). The paths are in ONE
place in the desktop code, `TrialSite.UpdatePath`, `TrialSite.RestorePath` and `TrialSite.ActivatePath` in
`src\Licensing\TrialStart.cs`, on the same base as the trial calls (`TrialSite.Base`, https://download.deepcarve.design;
a test server only on this PC). No redirects on these calls (as the trial calls). The `download.url` they give is
GitHub's signed asset link (`objects.githubusercontent.com` or `release-assets.githubusercontent.com`); setup and the
add-on take it only on those hosts (or download.deepcarve.design), and follow at most 5 redirects, each https and on
the same hosts.

### `POST {base}/api/trial/update`

The Trial add-on's update check: once each time CorelDRAW opens (25 s after), and Settings > Updates > Check now.

Body: `{ "key": "DCT-XXXX-XXXX-XXXX", "machineId": "<64 hex>", "appVersion": "0.1.12" }` (the kept trial key and this
PC's id, as `/api/trial/activate`; no key on the PC: the add-on does not call).

| Answer | Meaning | The add-on |
|---|---|---|
| `200 { "download": { "url", "sha256", "size", "version" } }` | a newer Trial build: `DeepCarveSetup-Trial.exe` of the newest `trial-v` release, as `/api/trial/verify` gives it | shows "DeepCarve x is ready"; Update downloads it (size and SHA-256 checked), takes it only when its payload carries `DeepCarve/DeepCarveLicense.dll` (a Full build is deleted), then installs it quietly when CorelDRAW closes, as before |
| `200 { "download": null }` | nothing newer for this version | "Up to date." |
| `403 { "error": "not_activated" }` | the key is not bound to this PC yet | activates the key ONCE (`POST /api/license/activate`, the add-on's own check-in), then asks the update ONCE more; still not activated: "This trial key is not active on this computer yet, so no update was looked for. Start CorelDRAW again with an internet connection." |
| `403 { "error": "not_available" }` | the block list (a blocked place) | nothing downloaded, nothing removed, the lock unchanged; "No update is available for this install." |
| `400 { "error": "bad_request" }` | no key or PC id it can read (a bug on our side) | nothing downloaded; "DeepCarve could not ask for updates, so no update was looked for. If this stays, call DeepCarve at 330 222 8060." |
| `403 { "error": "expired" }` | no update for this key | nothing downloaded; Settings: "This trial has ended, so it gets no more updates." |
| `403 { "error": "revoked" }` | | nothing downloaded; "This trial key is no longer active, so it gets no updates." |
| `403 { "error": "too_many_computers" }` | | nothing downloaded; "This trial key is in use on too many computers, so no update was looked for." |
| `404 { "error": "unknown_key" }` | | nothing downloaded; "The update server does not know this trial key, so no update was looked for." |
| `429 { "error": "slow_down", "retryAfter": <seconds> }` | 30 checks per key and PC an hour | no update check before then (kept in `update-hold.txt` in the license folder, so also not at the next CorelDRAW start; at most 7 days; 1 hour without `retryAfter`); "The update server asked DeepCarve to wait, so no update was looked for. It will look again after Dec 12, 2:01 PM." (this PC's time), also for each check while the wait runs |
| `500 { "error": "server_error" }`, or no answer | | "Could not reach the update server." |
| anything else (a 404 page while the route does not exist, an unreadable body) | | "The update server gave an answer DeepCarve could not use. Nothing was downloaded." |

`url` must be https on the download hosts, `sha256` 64 hex, `size` > 0, `version` a.b.c. The website answers
`download` only for a version newer than `appVersion` (the add-on also compares). The website's order: `bad_request`,
`not_available` (place), `slow_down`, `unknown_key`, `revoked`, `expired`, then a PC not bound: `too_many_computers` or
`not_activated`, then the download or null.

### `POST {base}/api/full/restore`

After a confirmed deepcarve.online sign-in from the Trial prompt ("Sign in", any time): the Full edition replaces the
Trial files once CorelDRAW is closed.

Header: `Authorization: Bearer <deepcarve.online access token>` (the `accessToken` of `/api/auth/session` for that
sign-in). Body: `{ "key": "DCT-...", "machineId": "<64 hex>" }` (the key may be empty on a PC that never had one).

| Answer | The add-on |
|---|---|
| `200 { "download": { "url", "sha256", "size", "version" } }`: the newest Full `DeepCarveSetup.exe` (a `v` release) | downloads it, checks size and SHA-256 and that it is the Full edition (no `DeepCarveLicense.dll` inside; a Trial build is deleted), then the helper puts it in place when CorelDRAW is closed |
| `401 { "error": "not_signed_in" }`: no token, or not a signed-in subscriber | stays locked: "The DeepCarve license server did not take this sign-in, so DeepCarve stays locked. ..." |
| `503 { "error": "account_unreachable", "retryAfter": 60 }`: the website could not ask deepcarve.online | stays locked, nothing downloaded or removed: "DeepCarve could not reach deepcarve.online. Try again in a minute." |
| `503 { "error": "no_release", "retryAfter": 600 }`: no Full release to hand out | nothing downloaded: "There is no DeepCarve download ready right now, so nothing was downloaded. Try again in 10 minutes. ..." |
| `429 { "error": "slow_down", "retryAfter": n }`: 20 an hour per IP, 10 per PC | nothing downloaded: "The DeepCarve license server is busy, so nothing was downloaded. Try again in a few minutes." |
| `400 { "error": "bad_request" }`: no key or PC id it can read | nothing downloaded: "DeepCarve could not ask for the download, so nothing was downloaded. ..." |
| other `5xx` | "The download server could not be reached. Nothing was downloaded. ..." |

The website's order: `bad_request`, `slow_down`, `not_signed_in` (no token), `account_unreachable`, `not_signed_in`
(not a subscriber), `no_release`, then the download. After a confirmed deepcarve.online sign-in the tools open as
before for every answer except `not_signed_in` and `account_unreachable` (DeepCarve stays locked then).

The website checks the token against deepcarve.online (signed in, an active subscription) before it hands out the
Full link. The desktop sends the token only in this header of this call: never in a log line, a message, a file or
any other request.

Code only, not yet tried: tested against a made-up site on 127.0.0.1 that answers in the website's order
(`src\Licensing\TrialUpdateSelfTest.cs`, run by `tools\check-license.ps1`: "trial update and restore OK").

## The Trial edition's hosts (owner, 2026-12-12)

Every Trial build (the add-on, the trial gate and its helper, DeepCarve Files, the Trial setup and the registration
setup) may name only these network hosts:

| Host | For |
|---|---|
| `download.deepcarve.design` | every trial, license, update, restore and download call (https) |
| `deepcarve.online`, `api.deepcarve.online` | the sign-in and the subscription check, and the signed-in account's own data (orders, pricing, quotes, stage files, shop setup, proof upload): the owner's exception for deepcarve.online. Never a trial, license, update, restore or download call. |
| `objects.githubusercontent.com`, `release-assets.githubusercontent.com` | only as the website's download link and its redirects |

No WebView2 bootstrapper is downloaded (setup shows the still welcome without the runtime). Nothing else: not
`github.com` or `api.github.com`, nothing of HubSpot, not `deepcarve.design` without `download.`, not the DeepCarve
beta site (a Trial build is compiled with `DEEPCARVE_PINNED_HOSTS`: its stage tabs have production only).
`tools\check-hosts.ps1` checks:

- **source**: every string literal of the C# the Trial builds compile; every text file of the add-on's pages in `ui`
  (html, js, css, json, svg, md, txt and the licence files), `ui\index.html` included (the page the docker and
  DeepCarve Files open; its change log is left out only while it holds nothing but text markup); and the text setup
  embeds (`src\DeepCarveSetup\Intro`, `register.txt`). Pages are read outside comments for `scheme://host`,
  `//host`, and bare host names (name.com, .net, .org, .online, .design ...; in code pages inside quoted strings), so
  a URL put together in code (`"https://" + SITE`) is caught by its parts. Licence texts (`OFL.txt`, `LICENSE*`,
  `*.LICENSE.txt`, `README-LGPL.txt`) are listed, not checked.
- **binary**: DeepCarve's **own** compiled code only: the string literals (`#US` heap) and the attribute arguments
  and constants (`#Blob` heap) of each compiled Trial program (add-on, gate, helper, DeepCarve Files, both setups).

What it does **not** read (a limit, said plainly): the resources embedded in the setups (their sources are scanned
above), the setups' payload as a whole (its DeepCarve programs are scanned one by one, its pages as source), the
third-party DLLs (Newtonsoft.Json, the Microsoft WebView2 DLLs and WebView2Loader.dll) and the Authenticode
signatures. Their bytes name `github.com` (Newtonsoft's RepositoryUrl, the Geist font licence's
github.com/vercel/geist-font), `www.newtonsoft.com`, `www.nuget.org`, `learn/docs/www.microsoft.com`,
`microsoft.webview2runtime.dev` and certificate CRL/OCSP hosts: metadata and licence text that nothing in DeepCarve
fetches. So "every network address" means every address DeepCarve's own code and pages name.

Data-driven addresses are not pinned by either scan. The one such Trial path: a proof's media link that comes from the
signed-in deepcarve.online account (`Proofs\LocalFiles.cs` `DownloadAsync`, https only, any host the account data
names, redirects followed). The trial, license, update, restore and download calls are pinned at run time too:
`TrialClient.MakeHttp` and `LinkReleaseSource.MakeHttp` follow no redirect by themselves, and `TrialStart`,
`TrialUpdates` and `UpdatePolicy` pass `TrialSite.IsDownloadHost` for the link and every redirect.

`tools\check-license.ps1` (from `check-build.ps1`) prints "trial host pin OK", which
`tools\publish-release.ps1` requires, and `tools\make-setup.ps1` checks the Trial add-on, the Trial setup and the
registration setup it makes. `TrialUpdateSelfTest` checks the constants (`TrialSite`, `TrialClient.ActivateUrl`,
`SessionCheck.ProductionWeb`) and that a link off the list is refused.