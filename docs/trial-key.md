# DeepCarve trial key: what the website and the desktop tool agree on

Written 2026-12-11. The website (deepcarve.design) and DeepCarve for CorelDRAW (branch `convention-trial`)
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
| `429` | `{ "error": "slow_down" }` | Try again later; keep the old answer meanwhile. |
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
them. Default: 2 PCs per key (changeable on the dashboard).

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
