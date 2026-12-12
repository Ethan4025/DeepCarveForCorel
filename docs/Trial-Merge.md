# Two editions on main: Full and Trial

Written 2026-12-11 (first as "the convention-trial branch"; rewritten the same day when the two were made editions
of one codebase). The key format and the website calls: `docs\trial-key.md`.

Owner, 2026-12-11: "I want to keep it in sync with the main copy, the difference is the authentication of the usage
... a free trial version that will stop working after the 30 days unless a real deepcarve.online subscription is tied
to the install, we need to be able to update the features in the other version of the install without touching the
auth." So there is **one codebase and two builds**. The feature code is the same in both and never names an edition;
only the license policy differs.

| | Full (the default) | Trial |
|---|---|---|
| Build | nothing extra | `-p:DeepCarveEdition=Trial` (defines `DEEPCARVE_TRIAL`) |
| License policy | `FullPolicy`: today's behaviour, unchanged (the subscription check as it is, no lock) | `TrialPolicy`: the 30-day trial key, then a deepcarve.online subscription; the lock and the removal after it |
| Add-on folder | no DeepCarveLicense.dll, no helper | DeepCarveLicense.dll and DeepCarveLicenseHelper.exe beside DeepCarve.dll |
| Release tags | `v0.1.N` | `trial-v0.1.N` |
| Release assets | `DeepCarveSetup.exe`, `release.json` | `DeepCarveSetup-Trial.exe`, `DeepCarveRegister.exe`, `release-trial.json` |
| The add-on's updates | take only `v` releases, from the releases repo with the read-only key built in | **no GitHub key in any Trial file** (2026-12-12): download.deepcarve.design's `/api/trial/update` with the trial key gives the link to the newer `DeepCarveSetup-Trial.exe` (live 2026-12-12, `docs\trial-key.md`) |
| Website file | `dist\DeepCarveSetup.exe` (sign in first) | `DeepCarveRegister.exe` of the newest `trial-v` release (the registration setup, built as `dist\DeepCarveSetup-Trial-Register.exe`: form, phone check, trial key); https://download.deepcarve.design/ serves it |

A feature fix is made once, on main, and both editions get it at their next build. Nothing in the auth has to be
touched for that, and nothing has to be merged between branches.

## Build each edition

    powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1 -NoFonts                      # Full: dist\DeepCarve, dist\DeepCarveSetup.exe
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1 -NoFonts -Full                # Full, with the add-on inside: dist\DeepCarveSetup-Full.exe
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1 -NoFonts -Full -Edition Trial # Trial: dist\DeepCarve-Trial, dist\DeepCarveSetup-Trial-Full.exe
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1 -NoFonts -Register            # also dist\DeepCarveSetup-Trial-Register.exe

`make-setup.ps1` checks that the Trial add-on carries DeepCarveLicense.dll and the helper and that the Full one
carries neither. The registration setup is always the Trial edition (it gives out trial keys).

Releases: `tools\publish-release.ps1 -Edition Full|Trial|Both`. Full publishes as before (unchanged). Both is for
`-WhatIf` and `-DryRun` only.

### Publish a Trial release

Owner, 2026-12-11: "sign-up happens inside the installer". The website (https://download.deepcarve.design/) hands the
**public** the asset named exactly `DeepCarveRegister.exe` from the newest `trial-v` release (it needs GitHub's sha256
digest on it), and `/api/trial/verify`'s `download` (after the phone check) links `DeepCarveSetup-Trial.exe` of the same
release. So a Trial release carries three assets, all from one commit and one version:

| Asset | Built as | Who takes it |
|---|---|---|
| `DeepCarveSetup-Trial.exe` | `make-setup.ps1 -Edition Trial -Full`: `dist\DeepCarveSetup-Trial-Full.exe` (the Trial add-on with the trial gate inside) | the registration setup's download, and the Trial add-on's updater |
| `DeepCarveRegister.exe` | `make-setup.ps1 -Register`: `dist\DeepCarveSetup-Trial-Register.exe`, renamed (no add-on files, **no download key**) | the website's download button |
| `release-trial.json` | written by the script: `version`, `channel`, `file`, `sha256`, `size` of `DeepCarveSetup-Trial.exe`, and `register: {file, sha256, size}` of `DeepCarveRegister.exe` | the Trial add-on's updater (it reads only `file`) |

From the DeepCarve source folder, with everything committed and GitHub CLI signed in (`tools\update-key.txt` is not
needed for a Trial release: the Trial edition carries no key; when it is there, `check-no-key.ps1` looks for it):

    powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -Edition Trial -NoFonts -Bump none -DryRun -Notes "..."
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -Edition Trial -NoFonts -FromPreview -WhatIf
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -Edition Trial -NoFonts -FromPreview -Approved

1. The **dry run** runs the build check, builds both setups (`make-setup.ps1 -Full -Edition Trial -NoFonts -Register`)
   into `dist\release-preview-trial`, checks the Trial setup (add-on files, the trial gate, this version, **no update
   key**, no MLC fonts; `tools\check-no-key.ps1` on the setup and on every file inside its payload.zip: the run stops if
   a key is anywhere) and the registration setup: `tools\check-no-key.ps1` (no download key in its bytes; the run stops if one
   is inside) and that it is the Trial registration build of this version (its `DeepCarve.register` marker, the trial
   start code, the trial public key, no add-on files, no key resource). It lists the three files with sizes and SHA-256
   and, only when everything passed, stamps them in `dryrun.json` with the commit.
2. **-FromPreview -WhatIf** shows every check on those files again (the same SHA-256, the same commit, no uncommitted
   changes, `release-trial.json` matching both files, the two setups looked into again) and the `gh release create` line.
   Nothing is published.
3. **-FromPreview -Approved** publishes exactly those files, or nothing. **-Approved means the owner said yes to this
   Trial release**; without it the script stops. A Trial release is also refused without the trial public key built in.
   A real Trial run without -FromPreview (`-Edition Trial -Approved` alone, which would rebuild, could bump the
   version and publish from uncommitted source) is refused (review, 2026-12-12): only -FromPreview checks the commit.

There is no end-to-end install test for the Trial release (`tools\test-small-setup.ps1` is the Full edition's). After
publishing, check on GitHub that both `.exe` assets show a sha256 digest; the website skips a release without one.

## The separate parts

| Part | What it is |
|---|---|
| `src\Directory.Build.props` | `DeepCarveEdition` (Full unless given) and, for Trial, the `DEEPCARVE_TRIAL` constant. |
| `src\DeepCarveForCorel\Policy\ILicensePolicy.cs` | The one question the add-on asks: `LicensePolicy.Current` (Full or Trial) — start, may the tools run, show the prompt, changed. `FullPolicy` is in this file. |
| `src\DeepCarveForCorel\Policy\TrialPolicy.cs` | The Trial policy (whole file `#if DEEPCARVE_TRIAL`): starts the trial gate inside CorelDRAW, passes sign-in changes on, asks the gate. Was `Trial\TrialHooks.cs`. |
| `src\DeepCarveForCorel\Policy\UpdatePolicy.cs` | Where this build's updates come from (2026-12-12). Full: the releases repo with the built-in key, as before. Trial: `SiteUpdateSource` (deepcarve.design's `/api/trial/update`, then the link: https, at most 5 redirects, size and SHA-256), and only a download with `DeepCarve/DeepCarveLicense.dll` inside is installed. `Updates\UpdateService.cs` asks only this. |
| `src\DeepCarveForCorel\Policy\ReleaseNames.cs` | Tag prefix and asset names of each edition, used by the updater, `release.json` checks, the setups and the restore. |
| `src\DeepCarveForCorel\Policy\LicensePolicySelfTest.cs` | The policy and release names of the edition it is built in (run in both builds). |
| `src\Licensing\*.cs` | All the trial code: the key, the PC id, the signed-answer check, the kept answer, the sign-in mark, the decision, the config file, the removal and restore, the prompt windows, the registration setup's trial start (`TrialStart.cs`), the self-tests. Namespace `DeepCarve.Licensing`. Built only into the Trial edition. `TrialPublicKey.cs` holds the trial public key. |
| `src\Licensing\TrialUpdates.cs` | The Trial update check (`TrialUpdates.AskAsync`: the kept key and the PC id to `/api/trial/update`, a 429's `retryAfter` kept in `update-hold.txt`) and the restore's source (`FullRestoreSource`: `/api/full/restore` with the sign-in's token, then the link). Both routes are live (2026-12-12; `docs\trial-key.md`, "Updates and restore"); their paths and the allowed hosts are in `TrialSite`. |
| `src\DeepCarveLicense\DeepCarveLicense.csproj` | Builds `src\Licensing` into **DeepCarveLicense.dll** (Trial only). It stays in the add-on folder after a removal (it holds the prompt). |
| `src\DeepCarveLicenseHelper\` | **DeepCarveLicenseHelper.exe** (Trial only): started from a temp copy, waits until CorelDRAW is closed, then removes the working files or puts a download back. |
| `src\DeepCarveLicense\Locked\*.xslt` | The prompt's workspace files, shipped in the Trial add-on folder. A removal copies them over AppUI.xslt / UserUI.xslt. |
| `src\DeepCarveSetup\RegisterTrial.cs` | The registration setup's own form (2026-12-12, replaces the HubSpot form), the key reserved at `/api/trial/open` as the launcher opens, "not available", the phone check and the help screen (Trial only). |
| `src\Licensing\DiskSerial.cs` | The system drive's physical disk serial (late-bound WMI), normalised, for `/api/trial/open`. Only setup sends it. |
| `tools\check-hosts.ps1`, `tools\HostPin.cs` | The Trial edition's host pin (2026-12-12): every string literal of the Trial sources, every text file of the pages, and DeepCarve's own compiled strings, attributes and constants, against the allowed hosts. |
| `src\DeepCarveSetup\TrialFolderAccess.cs` | Setup gives the Windows **Users** group Modify on `Addons\DeepCarve` (Trial only, compiled only into the Trial setup), so the removal and restore need no Windows "allow changes" box. |
| `src\Shared\AddonFolderAccess.cs` | The Full setup and the Full updater take that rule away again (review, 2026-12-11), so a PC that once had the Trial never runs Full from a folder every user can change. The restore tries too, but usually lacks the rights; then the next Full update does it. |
| `tools\check-license.ps1` | Builds the Trial parts, runs the license self-test, the registration setup's trial start against a made-up site, the Trial add-on and setup builds, the Trial policy self-test, and the edition source check. Run at the end of `tools\check-build.ps1`. |

## The hook lines in feature files

The only places outside the folders above that know there is a policy:

- `src\DeepCarveForCorel\AddonRuntime.cs`: `LicensePolicy.Current.Start()`.
- `src\DeepCarveForCorel\Tools\SubscriptionLock.cs`: `Open` asks `LicensePolicy.Current.Decides`, `Check` asks `Prompt`, `Hook` listens to `Changed`. In the Full edition these answer "not mine to decide", so SubscriptionLock does exactly what it did before.
- `src\DeepCarveForCorel\DeepCarveForCorel.csproj`: the ProjectReferences to DeepCarveLicense and the helper, only when `DeepCarveEdition` is Trial.
- `src\DeepCarveSetup\Program.cs` and `QuietUpdate.cs`: `TrialFolderAccess` after a good install, inside `#if DEEPCARVE_TRIAL`.
- `src\DeepCarveSetup\RegisterForm.cs`: the registration's form, phone check, "not available" and help screen, inside `#if DEEPCARVE_TRIAL` (`RegisterTrial.cs`).
- `tools\check-build.ps1`: the `src\Licensing` compile includes (Trial only), and one line at the end that runs `check-license.ps1`.

**The edition source check** (check-license.ps1, "edition source check OK") reads every .cs, .js and .html of the
add-on (outside `Policy\`), DeepCarve Files, `src\Shared` and `ui` for "trial", "edition", `DEEPCARVE_TRIAL`,
`DeepCarve.Licensing`, `LicenseGate` or `TrialPolicy`, and fails on any. Feature code stays edition-free; new tools
need nothing extra, since every tool already asks `SubscriptionLock`.

## The checks

    powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-build.ps1 -Name ed

must print the usual OK lines and then: `license build OK`, `license gate: ...`, `license self-test OK`,
`installer trial flow OK`, `trial update and restore OK`, `trial add-on build OK`, `trial policy, update and setup self-tests OK`,
`trial build key scan OK`, `edition source check OK`. `trial update and restore OK` is `src\Licensing\TrialUpdateSelfTest.cs`
against a made-up deepcarve.design and deepcarve.online on 127.0.0.1; `trial build key scan OK` runs `tools\check-no-key.ps1`
on the Trial add-on, DeepCarveLicense.dll, the helper and the Trial setup (and a payload.zip of them), and checks that it
finds the key-reading code in the Full build. The Trial policy self-test also checks that no `UpdateKey` or
`GitHubReleaseSource` type and no key resource is in the Trial DeepCarve.dll or DeepCarveLicense.dll.
The Trial add-on build runs LicensePolicySelfTest, UpdateSelfTest and SetupFlowSelfTest (the update and setup tests
use `ReleaseNames.Current`, so the same tests check the Full names in the Full build and the Trial names here).
`publish-release.ps1` asks for each of these lines by name.

## What lives where on the PC (Trial edition)

`Documents\DeepCarve\License\` (in Documents, not AppData: CorelDRAW runs as a packaged app and the helper runs
outside it):

| File | What |
|---|---|
| `trial.json` | The key and the kept signed trial answer (only the signed part is trusted). The registration setup writes it after the install, so CorelDRAW never asks for the key. |
| `subscription.dat` | When deepcarve.online last confirmed a sign-in. Protected with Windows DPAPI for this Windows user. |
| `restore.json` | The config file, always kept: key, trial or subscription, add-on folder, version, where the shop settings are, and the files a removal took out with their SHA-256. |
| `settings-backup\` | A copy of the shop settings files (`%LOCALAPPDATA%\DeepCarveForCorel\*.json`). |
| `download\` | A restore download while it waits for CorelDRAW to close. |
| `license.log` | What the gate did (never a password, token, cookie or email). |

The shop settings, the sign-in (browser data), the drawings and CorelDRAW itself are never removed.

## What the Trial edition does in each state

| State | Tools | Files |
|---|---|---|
| Trial | work | kept |
| Subscription (deepcarve.online sign-in confirmed in the last 14 days) | work | kept |
| Needs key (first run without a key from the registration setup) | locked; the key prompt shows | kept |
| Needs sign-in (on a subscription, not confirmed lately, no sign-out seen) | locked | kept |
| Offline (before day 30: the trial answer ran out without a check-in) | locked: connect to the internet | kept |
| Clock back (set back, or proven ahead: over a day ahead of the website when the kept answer came in) | locked: set the date and time | kept |
| **Ended** (day 30 reached by this PC's clock against the signed end date, online or offline; deepcarve.design's `expired` or a signed "not active"; key stopped; or the subscription signed out after its 14 days) | locked | **removed once CorelDRAW is closed** |

Day 30 removes the files on or off line (owner 2026-12-11: "No, remove on day 30"): once this PC's clock reaches the
signed `subscription.ends`, the trial is Ended whether or not the kept answer has run out, and the files go once
CorelDRAW is closed. Before day 30 an answer that ran out only locks (Offline). The one exception is a clock proven
wrong: when the kept answer came in while this PC's clock was over a day ahead of the website's issued time (a dead CMOS
battery, a wrong year), the trial only locks (Clock back, "set the date and time") and nothing is removed until a
check-in with the clock put right replaces that answer. A clock up to an hour behind the website is accepted (setup and
check-in) and is not taken for a clock set back afterwards. After Ended the restore config and the settings copy in
`Documents\DeepCarve\License` stay, so a confirmed deepcarve.online sign-in with an **active subscription** opens the
tools and brings everything back (as the Full edition). A trial user has no paid account to sign in with: nothing in
DeepCarve puts the trial files back, even when a later check-in says the trial is still running.

Signing in from the prompt (any time, also during the trial) checks the sign-in, then asks deepcarve.design's
download.deepcarve.design's `/api/full/restore` (live 2026-12-12) with the sign-in's access token for the newest **Full** setup (2026-12-12: no longer the
releases repo with a built-in key), checks its size, SHA-256 and that it is the Full edition (no DeepCarveLicense.dll
inside), and puts it in place when CorelDRAW is closed ("a non 30 day version"). From then on only the subscription
counts. `401 not_signed_in`, or `503 account_unreachable` ("DeepCarve could not reach deepcarve.online. Try again in a
minute.") from the website: DeepCarve stays locked, nothing is removed, and it says so. `503 no_release`, `429
slow_down` and `400 bad_request` download nothing, each with its own words. The token is never logged or written.

## Owner decisions, 2026-12-12

- **Own registration form**: the HubSpot form is gone from the Trial and registration builds (no HubSpot script, page,
  stand-in or address); setup's own WinForms form posts to `/api/trial/start` directly; WebView2 only plays the intro
  animation (`docs\Updates.md`, "The registration setup").
- **Block list** (`docs\trial-key.md`, "The block list"): `403 not_available` -> setup's "not available" screen (Close
  only, no download); in the add-on, Settings says "No update is available for this install." (nothing removed, the
  lock unchanged).
- **Live update and restore answers** (`docs\trial-key.md`, "Updates and restore"): `not_activated` -> activate once
  (`/api/license/activate`), ask once more; the restore's 503s, 429 and 400 as above.
- **Host pin** (`docs\trial-key.md`, "The Trial edition's hosts"): a Trial build names only download.deepcarve.design,
  deepcarve.online, api.deepcarve.online (sign-in, subscription and the account's own data) and GitHub's two signed file
  hosts (as the site's link). `tools\check-hosts.ps1` checks the sources and pages (ui\index.html too, json, svg, md,
  bare host names and //host) and DeepCarve's own compiled strings, attributes and constants (not third-party DLLs,
  signatures or embedded resources as bytes; a proof media link from account data is not pinned); `check-build.ps1` prints "trial host pin OK" and `publish-release.ps1`
  stops without it. A Trial build is compiled with `DEEPCARVE_PINNED_HOSTS` (no DeepCarve beta site in its stage tabs).

## Turning it on

The trial gate is **on** (2026-12-11): the trial public key is built in (`BuiltModulus` and `BuiltExponent` in
`src\Licensing\TrialPublicKey.cs`, from `npm run key:public` in the deepcarve-design folder, checked against the site's
signing key). Trial builds now lock after 30 days. Code only: not yet tried in CorelDRAW. A new key pair means pasting
the new values there and a new release. (A build with the key emptied would lock nothing, remove nothing and call
nothing, and the registration setup would keep only the key.) The self-tests never rely on the built-in key: they sign
with a throw-away key through `TrialPublicKey.UseForTest` / `LicenseGate.UseForTest` and put it back afterwards.

The Full edition is not touched by any of this: it compiles no `src\Licensing` file (`tools\check-build.ps1` adds them
only with `DeepCarveEdition=Trial`), so it has no gate, no call to deepcarve.design and no removal. Proved by
`src\DeepCarveForCorel\Policy\LicensePolicySelfTest.cs` (Full branch: the Full policy decides nothing, no
`DeepCarve.Licensing` type is in DeepCarve.dll, the tools open without a sign-in), run by `tools\check-build.ps1`, and by
`tools\make-setup.ps1`, which stops when a Full add-on carries trial files.

## Honest limits

- **Not tried inside CorelDRAW yet**: the locked docker, the WebView2 sign-in window, and the helper started by
  packaged CorelDRAW were only built and self-tested, not run in CorelDRAW.
- **The registration setup's first screen is the exported hello film, played as a video with sound** (owner,
  2026-12-12; code only, not yet tried on a convention PC): `Intro\hello.mp4` (~10 MB, H.264 + AAC, music baked in,
  ~12.4 s) is embedded as `DeepCarve.intro.mp4` and served from memory on setup's virtual host
  (`setup.deepcarve.example`, a reserved name that never resolves) by `RegisterForm.OnPageRequested` with byte-range
  support; no temp file, no network. The page is `Intro\intro-video.html`. WebView2 blocks autoplay-with-audio by
  default, so `WebSetup.Options` adds `--autoplay-policy=no-user-gesture-required` wherever the environment is created.
  Get started is gated on the film's `intro|end` message (its natural end, Skip, or the fallback), not a fixed timer;
  the old ~6 s length no longer gates it. On an early Skip the page seeks the film to its end (`end()` sets
  `currentTime = duration`) before pausing, so the window lands on the clean solid `#F0F7FF` tail instead of freezing
  on a mid-animation frame. Fallbacks, logo always with the wordmark: if the video errors / cannot load
  or `prefers-reduced-motion` is set, the page falls back to the hand-built recreation (`Intro\intro.html`) held on its
  end frame (`recreation.html#end`); if WebView2 is absent or the pages cannot open, the drawn `IntroStill` welcome
  shows. The setup `.exe` grows ~10 MB (owner accepted). Only the intro was swapped: the licensing / download flow,
  the `/open` launch-time flow and the obfuscator are untouched (a separate later pass). The film plays in WebView2
  only as built and self-tested (screenshot mode drives the end state and the fallback, not a real decode); it was not
  watched play on a convention PC.
- **The registration setup's trial start follows the website's code** (`docs\trial-key.md`, "Installer trial start",
  checked against deepcarve.design's code 2026-12-11), but it was tested only against a made-up site on 127.0.0.1 that
  answers as that code does, never against the deployed site. No text message was sent and no lead was made.
- **The key is reserved as the launcher opens** (owner, 2026-12-12; code only, not yet tried): while the welcome film
  plays, before the form, setup calls `/api/trial/open` with this PC's id and its system-drive serial (`DiskSerial.cs`;
  the OS drive's `Win32_DiskDrive.SerialNumber` through late-bound WMI, so no project gains a `System.Management`
  reference). Get started waits for a reserved key (a 200); a block/closed is the "not available" screen, anything else
  the help/contact screen whose Try again re-runs `/open`. The form never opens without a reserved key, so a computer
  retrying later from another place with other details is recognised and sent to support (`RegisterForm.cs`,
  `RegisterTrial.cs`). Only setup sends the disk serial, and only here; `machineId` is unchanged. Tested against the
  made-up site's new `/open` route only (`TrialSignupSelfTest.cs`), never the deployed site.
- Someone who stays offline and sets the PC clock back can keep the trial until the kept answer's `expires`.
- Day 30 goes by this PC's clock (against the signed end date), with or without internet. A PC clock set ahead past
  day 30 after the kept answer came in (not proven ahead, for example a CMOS reset mid-trial) removes the files early.
  Only a deepcarve.online sign-in with an active (paid) subscription brings them back. A trial user has none: once the
  clock is put right a check-in says the trial is on again, but nothing puts the trial files back, so CorelDRAW shows
  only the locked prompt. A mid-trial clock jump past day 30 therefore ends the trial for good on that PC unless the
  shop pays. Running the registration setup again is the likely way back, but it was never tried (nothing in it takes
  the lock note `DeepCarve locked.txt` away). A clock that was already over a day ahead when the answer came in only locks.
- The sign-in mark (DPAPI) is not a signed answer from deepcarve.online; it stops casual editing and copying only.
- **No GitHub key in the Trial edition** (2026-12-12; code only, not yet tried): its updates and the restore come from
  download.deepcarve.design's `/api/trial/update` and `/api/full/restore` (live 2026-12-12; `docs\trial-key.md`,
  "Updates and restore"). An expired or revoked trial, too many computers, an unknown key, not activated (after the
  one activation), not available, a bad request and a wait asked for (429) each have their own line in Settings instead
  of "Could not reach the update server." (`SiteUpdateSource.Words`, `UpdateService.CheckFailedWords`). Tested only
  against a made-up site on this PC. The Full edition still carries its key (docs\Updates.md).
- Giving Users Modify on the add-on folder means other programs on that PC could change DeepCarve's files too. After a
  restore to Full (sign-in) the rule usually stays until the next Full update or Full setup takes it away (the restore
  runs without administrator rights).
- While locked, the DeepCarve Files shortcuts point to a file that is gone.
- A new network card gives a new machine id: the dashboard must reset the key for that shop.
