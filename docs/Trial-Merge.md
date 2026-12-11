# The convention-trial branch: the 30-day key, the lock, and merging main in

Written 2026-12-11. Branch `convention-trial` only. The key format and the website calls: `docs\trial-key.md`.

Owner, 2026-12-11: "all of our authentication needs to be built separately so that we can update the functionality
portion of the program from the main branch and add on our download, license, and install to it." So the trial code
lives in its own folders, and the feature code only has a few small hook lines.

## The separate parts

| Part | What it is |
|---|---|
| `src\Licensing\*.cs` | All the trial code: the key, the PC id, the signed-answer check, the kept answer, the sign-in mark, the decision, the config file, the removal and restore, the prompt windows, the self-test. Namespace `DeepCarve.Licensing`. Never calls the feature code. |
| `src\DeepCarveLicense\DeepCarveLicense.csproj` | Builds `src\Licensing` into **DeepCarveLicense.dll**. It stays in the add-on folder after a removal (it holds the prompt). |
| `src\DeepCarveLicenseHelper\` | **DeepCarveLicenseHelper.exe**: started from a temp copy, waits until CorelDRAW is closed, then removes the working files or puts a download back. |
| `Locked\AppUI.xslt`, `Locked\UserUI.xslt` | The prompt's workspace files, shipped in the add-on folder. A removal copies them over AppUI.xslt / UserUI.xslt: they host `DeepCarve.Licensing.LockedDocker` in the DeepCarve Orders docker's place, so the DeepCarve workspace shows the prompt where DeepCarve was. |
| `src\DeepCarveForCorel\Trial\TrialHooks.cs` | The adapter between the add-on and the gate (start, sign-in changes, the lock question). |
| `src\DeepCarveSetup\TrialFolderAccess.cs` | Setup (which runs with administrator rights) gives the Windows **Users** group Modify on `Addons\DeepCarve`, so the removal and restore need no Windows "allow changes" box. Owner's choice: "Setup allows quiet removal". |
| `tools\check-license.ps1` | Builds the two projects and runs the license self-test. |

## The hook lines in feature files

Each is a few lines with a `convention-trial` comment. These are the only places a merge from main can conflict.

- `src\DeepCarveForCorel\Tools\SubscriptionLock.cs`: `Open` asks the trial gate first; `Check` shows the trial prompt when locked.
- `src\DeepCarveForCorel\AddonRuntime.cs`: `EnsureStarted` calls `TrialHooks.Start()`.
- `src\DeepCarveForCorel\DeepCarveForCorel.csproj`: ProjectReferences to DeepCarveLicense and DeepCarveLicenseHelper (so both land in `dist\DeepCarve`).
- `DeepCarveForCorel.sln`: the two project entries.
- `src\DeepCarveSetup\Program.cs`: both `CopyAddon` methods call `TrialFolderAccess` after a good install; `QuietUpdate.cs` too.
- `tools\check-build.ps1`: a compile include of `src\Licensing`, a `System.Security` reference, and one line at the end that runs `check-license.ps1`.

## Merging main in

    git fetch
    git checkout convention-trial
    git merge main

If git reports a conflict, it can only be in the hook lines above. Keep both sides (main's change and the trial hook
line), make sure the hook line is still there, then:

    powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-build.ps1 -Name trial

It must print the usual OK lines and **license self-test OK**. Then commit the merge.

New feature code on main needs nothing extra: every tool already asks `SubscriptionLock`, which asks the gate.

## What lives where on the PC

`Documents\DeepCarve\License\` (in Documents, not AppData: CorelDRAW runs as a packaged app and the helper runs
outside it):

| File | What |
|---|---|
| `trial.json` | The key and the kept signed trial answer (only the signed part is trusted). |
| `subscription.dat` | When deepcarve.online last confirmed a sign-in. Protected with Windows DPAPI for this Windows user. |
| `restore.json` | The config file, always kept: key, trial or subscription, add-on folder, version, where the shop settings are, and the files a removal took out with their SHA-256. |
| `settings-backup\` | A copy of the shop settings files (`%LOCALAPPDATA%\DeepCarveForCorel\*.json`). |
| `download\` | A restore download while it waits for CorelDRAW to close. |
| `license.log` | What the gate did (never a password, token, cookie or email). |

The shop settings, the sign-in (browser data), the drawings and CorelDRAW itself are never removed.

## What DeepCarve does in each state

| State | Tools | Files |
|---|---|---|
| Trial | work | kept |
| Subscription (deepcarve.online sign-in confirmed in the last 14 days) | work | kept |
| Needs key (first run) | locked; the key prompt shows | kept |
| Needs sign-in (on a subscription, not confirmed lately, no sign-out seen) | locked | kept |
| Offline (trial answer ran out without a check-in) | locked: connect to the internet | kept |
| Clock back | locked: set the date and time | kept |
| **Ended** (30 days over, key stopped, or the subscription signed out after its 14 days) | locked | **removed once CorelDRAW is closed** |

Signing in from the prompt (any time, also during the trial) checks the sign-in, downloads the newest release from
the releases repo, checks it, and puts it in place when CorelDRAW is closed ("a non 30 day version"). From then on
only the subscription counts.

## Turning it on

The gate is `Enforced` in code but stays **off** until the trial public key is filled in:
`LicenseGate.PublicKeyModulus` and `PublicKeyExponent` in `src\Licensing\LicenseGate.cs`. Get them with
`npm run key:public` in the deepcarve-design folder. A build without the key locks nothing, removes nothing and
calls nothing.

## Honest limits

- **Not tried inside CorelDRAW yet**: the locked docker, the WebView2 sign-in window, and the helper started by
  packaged CorelDRAW were only built and self-tested, not run in CorelDRAW.
- Someone who stays offline and sets the PC clock back can keep the trial until the kept answer's `expires`.
- The sign-in mark (DPAPI) is not a signed answer from deepcarve.online; it stops casual editing and copying only.
  Once deepcarve.online sends its signed answer (Subscription.cs, off today) that should take over.
- The restore downloads the newest release (today a main build, with no trial gate) with the read-only download key
  built into DeepCarveLicense.dll (make-setup's `obj\update.key`). Anyone can take that key out (docs\Updates.md).
- Giving Users Modify on the add-on folder means other programs on that PC could change DeepCarve's files too.
- While locked, the DeepCarve Files shortcuts point to a file that is gone.
- A new network card gives a new machine id: the dashboard must reset the key for that shop.
