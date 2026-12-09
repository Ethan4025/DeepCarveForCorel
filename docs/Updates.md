# DeepCarve updates: for the owner

Owner, 2026-12-09: "every time Corel opens it checks the repo to see if it needs to update, and if it does then it will fetch the needed files". Flow: "Ask, install on close". Kept private: "I do not want to make it public ... when we are finished building it we can host on DeepCarve".

How it works for the user: ui\help\updates.md. How it is built: docs\Updates-Plan.md.

## Where updates come from

The private GitHub repo **Ethan4025/DeepCarveForCorel-Releases**. It holds only GitHub Releases, never code:

- tag `v0.1.N`
- `DeepCarveSetup.exe`
- `release.json`: `{ version, channel, file, sha256, size, date, notes }`

During the beta every release is a test release (a GitHub "pre-release", channel `beta`), and every add-on takes it. After the beta we move to version 1: then the add-on's channel becomes `stable`, it takes only full releases, and each full release is published only after you approve it.

Later the source moves to deepcarve.online (`DeepCarveSource`, not built yet).

## 1. Make the read-only key (once, and again before it expires)

The add-on needs a key to read the private repo. You make it; nobody else should.

1. GitHub > your picture > **Settings** > **Developer settings** > **Personal access tokens** > **Fine-grained tokens** > **Generate new token**.
2. Token name: `DeepCarve updates (read only)`.
3. **Expiration**: pick a date (for example one year). Write it down: a new build must go out before then (step 4).
4. **Repository access**: **Only select repositories** > **Ethan4025/DeepCarveForCorel-Releases** (that one only).
5. **Permissions** > **Repository permissions** > **Contents: Read-only**. Leave every other permission at **No access** (GitHub adds **Metadata: Read-only** by itself; that is fine).
6. **Generate token** and copy it.

## 2. Save it on the build PC

Save the key as **one line** in

    tools\update-key.txt

of the DeepCarve source folder. That file is in `.gitignore`: it never goes to git. Do not paste the key in chat, e-mail or anywhere else.

`tools\make-setup.ps1` (and `publish-release.ps1`) run `tools\make-update-key.ps1` first, which writes it, lightly scrambled, into `src\DeepCarveForCorel\obj\update.key`; the build puts that inside DeepCarve.dll. It prints only `Update key: embedded` or `Update key: not found, updates will be off`.

A setup built without the key works, but its Settings say **Updates are not set up on this copy.** and it never looks for updates.

## 3. Publish a release

    powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -Notes "What changed, in plain words"

It:

1. raises the version 0.1.N to 0.1.N+1 in `src\Directory.Build.props` (`-Bump none` keeps it);
2. stops if `tools\update-key.txt` is missing (`-AllowNoKey` builds anyway, without updates);
3. runs `tools\check-build.ps1 -Name release` and needs its 7 OK lines;
4. runs `tools\make-setup.ps1` (`-NoFonts` is passed on);
5. writes `dist\release.json` with the setup's SHA-256 and size;
6. creates the pre-release `v0.1.N+1` with `DeepCarveSetup.exe` and `release.json` in Ethan4025/DeepCarveForCorel-Releases, using GitHub CLI (`C:\Program Files\GitHub CLI\gh.exe`, signed in as you).

If a step fails, the version number is put back. The notes go to GitHub through `dist\release-notes.txt`, so quotes in them are kept. If `v0.1.N+1` is already in the releases repo (for example a run that stopped half way while uploading), it stops and prints the `gh release delete ... --cleanup-tag` line to remove it; the add-on never takes a release that lacks either file.

To see what it would do without changing anything: add `-WhatIf`.

After the beta: `-Channel stable -Approved` makes a full release (no `--prerelease`); `-Approved` says you approved this release.

## 4. Before the key expires

The key is inside each build. When it expires, those builds can no longer find updates. So before the expiry date: make a new key (step 1), save it (step 2) and publish a release (step 3). Add-ons still on the old key pick that release up while the old key still works. Then the old key can be deleted on GitHub.

If a key ever leaks: delete it on GitHub (Fine-grained tokens > the key > Delete), make a new one and publish a release. Copies with the deleted key stop updating; give those shops the new installer by hand.

## Honest limits

- The key is only lightly scrambled inside DeepCarve.dll so it is not plain text. **Anyone who has the add-on can get it out** and download the installers with it.
- It **cannot read the code repo** (the key is only for Ethan4025/DeepCarveForCorel-Releases) and it **cannot change anything** (Contents: Read-only).
- So: put nothing in that releases repo that you would not hand to a DeepCarve customer.
- The download is checked against the size and SHA-256 in release.json, and the installer checks its own files, so a damaged download is never installed. This does not protect against someone who can publish to the releases repo; only you can.

## What the install does on the user's PC

- Downloads to `Documents\DeepCarve\Updates` (not `%LOCALAPPDATA%`: CorelDRAW runs as an MSIX package, and an installer outside the package would not see CorelDRAW's AppData).
- One Windows administrator prompt when the user clicks Update.
- Waits until CorelDRAW (and DeepCarve Files) are closed by the user; never closes them. Gives up after 24 hours.
- Does nothing when Windows is shutting down or signing out (the user "closed" CorelDRAW by shutting down), or when CorelDRAW was opened again: it writes `postponed: ...` and the note comes back at the next start.
- Backs up `Addons\DeepCarve` to `Documents\DeepCarve\Updates\Backup\<old version>` (only the newest backup is kept), installs, and puts the backup back if anything fails.
- Writes each step to `Documents\DeepCarve\Updates\update.log`.
- Never touches the user's settings, the workspace, fonts, shortcuts, shop setup or WebView2.

## Merging this work

The `updater` branch started from `f4a6ad7`; `main` has moved on (the Pricing work). Merge `main` into it before it goes in, never copy these files over `main`. In `tools\check-build.ps1` keep `PricingSelfTest` and the Pricing docker check from `main` and add `UpdateSelfTest` next to them, then run the build check again (7 OK lines).
