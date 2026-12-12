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

**The Trial edition has no key** (owner, 2026-12-12: "take the GitHub update key out of the Trial edition"; the Trial
setup goes to anyone who registers, and the key read the whole repo, the Full edition too). Everything below is the
Full edition's. A Trial build compiles no `UpdateKey.cs` or `GitHubReleaseSource.cs` (`DEEPCARVE_NO_UPDATE_KEY`) and
embeds no key; `tools\make-setup.ps1 -Edition Trial` writes none and runs `tools\check-no-key.ps1` on the Trial
programs, `DeepCarveSetup-Trial-Full.exe` and every file in its payload.zip; `tools\publish-release.ps1 -Edition Trial`
and its `-FromPreview` gate check the same ("no update key"). The Trial add-on asks deepcarve.design instead
(`POST /api/trial/update` with its trial key, same schedule: 25 s after CorelDRAW opens, and Check now), takes the
link it gives (https, size and SHA-256), installs only a Trial build, and waits as long as a `429 retryAfter` says
(Settings then says when it will look again; an ended trial, too many computers or an unknown key each get their own
line, not "Could not reach the update server.", which is kept for no answer and server errors). The
restore after a paid sign-in asks `POST /api/full/restore` with the sign-in's token. Both calls are proposed to the
website (`docs\trial-key.md`, "Updates and restore (proposed)"); code only, not yet tried.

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
3. runs `tools\check-build.ps1 -Name release` and needs each of its OK lines by name (the build, the self-tests, the pages, the license and Trial edition lines; any other line stops it);
4. runs `tools\make-setup.ps1 -Full` (`-NoFonts` is passed on) and copies `dist\DeepCarveSetup-Full.exe`, the setup with the add-on files inside, to `dist\release\DeepCarveSetup.exe`. It stops if that file holds no add-on files. The small setup for the website is never published as a release (see "The small setup for the website" below);
5. writes `dist\release.json` with that file's SHA-256 and size;
6. creates the pre-release `v0.1.N+1` with `DeepCarveSetup.exe` and `release.json` in Ethan4025/DeepCarveForCorel-Releases, using GitHub CLI (`C:\Program Files\GitHub CLI\gh.exe`, signed in as you).

If a step fails, the version number is put back. The notes go to GitHub through `dist\release-notes.txt`, so quotes in them are kept. If `v0.1.N+1` is already in the releases repo (for example a run that stopped half way while uploading), it stops and prints the `gh release delete ... --cleanup-tag` line to remove it; the add-on never takes a release that lacks either file.

To see what it would do without changing anything: add `-WhatIf`.

**-DryRun** (2026-12-10) does steps 1 to 5 for real (build check, both setups, release.json) but never talks to GitHub: `DeepCarveSetup.exe`, `release.json` and `release-notes.txt` go to `dist\release-preview`, it prints the tag, channel, file names, sizes and SHA-256, and the version is always put back. Then `tools\test-small-setup.ps1` installs that preview through the small setup's own code, from a test server on 127.0.0.1, with a made-up sign-in, into temp folders (nothing signed in, nothing published, CorelDRAW not touched). Both steps also check that the add-on inside is the version being published and, with `-NoFonts`, that it carries no MLC fonts.

**-FromPreview** (2026-12-10, after review): a build never gives the same bytes twice, so a normal run (which builds everything again) would publish files the test never installed. `-FromPreview` builds nothing: it publishes `dist\release-preview\DeepCarveSetup.exe` and `release.json` exactly as the dry run made them. The test writes `dist\release-preview\tested.json` only when it ends with "E2E OK": the SHA-256 of the release setup, release.json, the notes and the small setup `dist\DeepCarveSetup.exe`, and the git commit. `-FromPreview` stops, publishing nothing, unless all four files still have those SHA-256, that commit is checked out and had no uncommitted changes, release.json is the version in `src\Directory.Build.props` and the channel asked for, and the add-on inside the setup is that version, has the update key and (with `-NoFonts`) no MLC font. It never changes the version (so the version must already be committed: `-Bump patch` is refused) and uses the dry run's notes (a different `-Notes` is refused). `-FromPreview -WhatIf` shows all of these checks without publishing. `tools\test-release-preview.ps1` tests that gate on copies of the preview.

**-Edition Full|Trial|Both** (2026-12-11, two editions on main, `docs\Trial-Merge.md`): Full (the default) is everything above. Trial builds the Trial edition (`make-setup.ps1 -Full -Edition Trial`) and names it `trial-v0.1.N` with `DeepCarveSetup-Trial.exe` and `release-trial.json` (dry run: `dist\release-preview-trial`); a Trial add-on only ever takes `trial-v` releases and a Full one only `v` releases (`ReleaseNames` in `src\DeepCarveForCorel\Policy\ReleaseNames.cs`). A Trial release carries **three assets** (2026-12-11, owner: "sign-up happens inside the installer"): `DeepCarveSetup-Trial.exe` (the setup with the Trial add-on inside), **`DeepCarveRegister.exe`** (the registration setup built by `make-setup.ps1 -Register` from the same commit, `dist\DeepCarveSetup-Trial-Register.exe` renamed) and `release-trial.json` (also lists `register: {file, sha256, size}`). **What the website serves:** https://download.deepcarve.design/ hands the public `DeepCarveRegister.exe` of the newest `trial-v` release (GitHub's sha256 digest required), and `/api/trial/verify`'s `download` links `DeepCarveSetup-Trial.exe` of the same release. Before anything is published the script runs `tools\check-no-key.ps1` on `DeepCarveRegister.exe` (stops if a download key is inside) and checks it is the Trial registration build of this version (marker, trial start code, trial public key, no add-on files). A Trial release is published with a dry run, `-FromPreview -WhatIf`, then **`-FromPreview -Approved`**: `-Approved` is the owner's yes to that Trial release, asked each time; without it, or without the trial public key built in, nothing is published. A real Trial run is `-FromPreview` only (2026-12-12): `-Edition Trial -Approved` without it, which would rebuild from the working tree, is refused. The steps and what each prints: `docs\Trial-Merge.md`, "Publish a Trial release". Both runs Full then Trial, for `-WhatIf` and `-DryRun` only (a dry run needs `-Bump none`).

### The beta of 2026-12-10 (v0.1.11, without the MLC fonts)

`src\Directory.Build.props` already says 0.1.11 in git, so this one is built with **`-Bump none`** (with the default `-Bump patch` it would become 0.1.12). Owner, 2026-12-10: the MLC fonts stay out of what the website setup downloads (docs\Fonts.md), so **`-NoFonts`**. From the DeepCarve source folder, on the build PC, with everything committed, `tools\update-key.txt` there and GitHub CLI signed in:

    powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoFonts -Bump none -DryRun -Notes "..."
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\test-small-setup.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoFonts -FromPreview -WhatIf
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoFonts -FromPreview

The first must end with "Add-on in the setup: version 0.1.11, ... no MLC fonts" and the dry-run list; the second with "Stamped ...tested.json" and "small setup end to end: OK"; the third with "All checks pass" and no STOP line; the fourth with "Published DeepCarve 0.1.11 (beta) to Ethan4025/DeepCarveForCorel-Releases" and the SHA-256 of the small setup. Nothing may be committed or merged between the first and the fourth (the commit is checked); if anything changes, run all four again. The small setup (`dist\DeepCarveSetup.exe`) is not published by it: put that very file (the one the test checked, SHA-256 printed by the fourth step) on the website.

After the beta: `-Channel stable -Approved` makes a full release (no `--prerelease`); `-Approved` says you approved this release.

## 4. Before the key expires

The key is inside each build. When it expires, those builds can no longer find updates. So before the expiry date: make a new key (step 1), save it (step 2) and publish a release (step 3). Add-ons still on the old key pick that release up while the old key still works. Then the old key can be deleted on GitHub.

If a key ever leaks: delete it on GitHub (Fine-grained tokens > the key > Delete), make a new one and publish a release. Copies with the deleted key stop updating; give those shops the new installer by hand.

## Honest limits

- The key is only lightly scrambled inside DeepCarve.dll so it is not plain text. **Anyone who has the Full add-on can get it out** and download the installers with it. The Trial edition carries no key (2026-12-12, above), so the Trial setup handed to anyone who registers gives no way into the repo.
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

## The small setup for the website (sign in first, then download)

Owner, 2026-12-10: "the download starts after a valid login, not just if they have the setup file ... we could just publish [the setup exe] onto the website". Code only so far: not yet tried with a real sign-in.

`tools\make-setup.ps1` now makes two setup programs from the one project `src\DeepCarveSetup`:

| File | What it is | Where it goes |
| --- | --- | --- |
| `dist\DeepCarveSetup.exe` (about 1.6 MB) | The **small setup**. No add-on files inside. | The website. |
| `dist\DeepCarveSetup-Full.exe` (only with `-Full`) | The **full setup**: the add-on files inside, no sign-in, no internet. What `dist\DeepCarveSetup.exe` was until 2026-12-10. | Each release, under the name `DeepCarveSetup.exe` (`publish-release.ps1` does this). Also for a PC without internet. |

`dist\DeepCarve` (the add-on folder) is built as before, with or without `-Full`.

What the small setup does, in order (`src\Shared\SetupFlow.cs`; the window is `src\DeepCarveSetup\Program.cs` and `WebSetup.cs`):

1. **Sign in to DeepCarve.** A window opens with DeepCarve's own sign-in page (deepcarve.online). The password is typed into DeepCarve's page; setup never reads it. Only DeepCarve pages open in that window.
2. **Checking your sign-in.** Setup asks deepcarve.online whether the sign-in is good: the same question, through the same code, as the add-on (`src\Shared\SessionCheck.cs`). Closed window, refused, expired, no answer: setup stops with a plain message and **nothing is asked of the download source**. The button then reads **Sign in** to try again.
3. **Downloading DeepCarve <version>.** The newest release in the releases repo, through the add-on's own update code (`GitHubReleaseSource`), with a progress bar.
4. **Checking the download.** Size and SHA-256 against `release.json`, as the updater does (`src\Shared\VerifiedDownload.cs`). A download that does not match is deleted and nothing is installed.
5. **Installing.** The person presses **Install**; Windows asks for administrator rights once. The add-on files are read out of the downloaded full setup (its bytes are checked against the SHA-256 again by the part that has administrator rights; the downloaded program is **never started**) and copied by the small setup's own code into `CorelDRAW 2026\Programs64\Addons\DeepCarve`, with DeepCarve Files and its Desktop and Start menu shortcuts, the workspace, the Geist fonts and the shop setup file exactly as before. Releases come without the MLC fonts (2026-12-10): the font option is grayed out and the last lines say how to get them (docs\Fonts.md); fonts already on the PC are kept. The copy is all or nothing: if a file is in use, every file is put back and setup says so.
6. The last lines say to start CorelDRAW, and to close and start again a CorelDRAW or DeepCarve Files that is open. Setup never closes them: when one is running it asks the person to close it and press **Try again**.

The sign-in is kept in DeepCarve Files' own browser data (`%LOCALAPPDATA%\DeepCarveForCorel\WebView2Files`), so DeepCarve Files is signed in after setup, and a PC that is already signed in there is not asked again. No second store was made; setup writes no token, cookie or email to a file or a log of its own. **CorelDRAW asks for the sign-in once more** (its dockers keep theirs in another folder, and CorelDRAW runs as a packaged app; handing it over was not built).

The download lies in `%TEMP%\DeepCarveSetup-download` and is cleared at the next run. The add-on's own updates are not changed: they still download and run the full setup with `/waitpid /quiet /log`, with no sign-in.

### What to do to put it on the website

1. **Give the small setup a key of its own.** Make a **second** key on GitHub exactly as in section 1 (name it `DeepCarve website setup (read only)`; only **Ethan4025/DeepCarveForCorel-Releases**, **Contents: Read-only**, nothing else) and save it as one line in `tools\setup-key.txt` (in `.gitignore`, like the other one). Why: the small setup is a public file, and anyone can take its key out. With a key of its own you can revoke that key on GitHub, make a new one and put a new small setup on the website, and no installed add-on notices. If it carried the add-on's key (`tools\update-key.txt`), revoking would stop the updates of **every installed add-on** until each PC is set up again by hand. `make-setup.ps1` prints "Small setup: download key embedded (its own key, tools\setup-key.txt)" when it is in. Without `tools\setup-key.txt` the small setup is built with the add-on's key and `make-setup.ps1` warns: that one is for a test on your own PC only.
   - **Check both keys on GitHub before the file goes on the website** (Settings > Developer settings > Fine-grained tokens): each must list only DeepCarveForCorel-Releases and **Contents: Read-only**. Nobody but you can see this; it was not checked from here. It matters more than it looks: nothing is signed, so a key that could also *write* would let whoever takes it out of the public file publish their own "newer version", and every installed add-on would offer it and install it with administrator rights.
2. Run `powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1` and put **`dist\DeepCarveSetup.exe`** on the website. Never `DeepCarveSetup-Full.exe`: that one installs without any sign-in.
3. A release must be in the releases repo for it to download. The release format did not change, so the small setup installs the newest release that is there; v0.1.11 (beta, without the MLC fonts, section 3) is the first one meant for it. It installs whatever the newest release is, so it never needs rebuilding for a new version; it needs rebuilding only when the key changes (step 4 above).
4. Try it once yourself before it goes on the site: sign in with a real account, let it download, press Install, then start CorelDRAW and DeepCarve Files.
5. **On a PC with a newer DeepCarve than the newest release** (your own PC with a test build): the small setup says so before installing ("This PC has DeepCarve ..., which is newer than this download", or "... not the same build as this download") and the button reads **Install anyway**. Pressing it puts the published release over your build; run your own build-and-copy script afterwards to get your build back. A customer's PC never sees this: their DeepCarve always comes from a release.

### Rolling back

Nothing that is installed today changes until you publish. If the small setup does not work: take it off the website and hand out `DeepCarveSetup-Full.exe` (or the `DeepCarveSetup.exe` of any release) as before. Installed add-ons and their updates do not depend on the small setup.

### Honest limits of the sign-in gate

- It is a **soft gate**. The small setup must carry the read-only key to download, and it is a public file: anyone can take the key out of it (it is only lightly scrambled) and download the installers **without signing in**. Before 2026-12-10 the key was only inside files a customer already had; on the website it is inside a file anyone can have. A real gate needs deepcarve.online to hand out the download itself after checking the sign-in (`DeepCarveSource`, not built), so that no key is in the public file.
- The key cannot read the code repo, and cannot change anything **if it was made Contents: Read-only** (section 1, step 5). That was never checked from the build PC: look at it on GitHub.
- **Nothing is signed.** `release.json` (the check code) and the setup come from the same repo with the same key, so the check proves only that the download is what the repo holds. The safety of every update and every install rests on nobody but you being able to write to the releases repo. A stronger fix (not built): sign `release.json` with a key that is kept off GitHub and have the add-on and the small setup check the signature.
- Every request made with a key counts against your GitHub account's hourly allowance. Someone who takes the key out of the public file and loops requests can use it up for a while; then update checks and new installs fail until the hour is over or the key is revoked. Another reason for the key of its own above.
- **Any DeepCarve account passes** (owner, 2026-12-10: that is what is wanted for now): setup checks that the sign-in is good, not the subscription or the role.
- For now the small setup carries the add-on's own key (owner, 2026-12-10: "we will remove the key from the exe and put on the website later, but for now just make the flow work"); `make-setup.ps1` keeps warning about it until `tools\setup-key.txt` exists.
- The MLC fonts: decided 2026-12-10, releases are published with `-NoFonts`, so the releases repo holds no MLC fonts from v0.1.11 on (docs\Fonts.md says how a shop gets them now). **Releases published before (v0.1.10 and older) may still carry them**: with the key in a public file those are in reach of anyone who takes it out. If that matters under the MLC license, delete those older releases on GitHub once v0.1.11 is out (installed add-ons only ever take the newest).
- The full setup has no gate at all: whoever has that file can install.
- Nothing is code signed: Windows SmartScreen will warn about the small setup when it is downloaded from the website ("unknown publisher").
- The sign-in window and DeepCarve itself need Microsoft's WebView2 runtime; a PC without it is told so before anything is downloaded.
- A PC without CorelDRAW 2026 can't install: DeepCarve Files lives inside the add-on folder, as before.

## The registration setup (convention)

Owner, 2026-12-11: "Update the installer menus to be branded for deepcarve. and can we include this [HubSpot form] in the code to have them register their copy of it", then "for now we just need the .exe to build an installer for the main version that is branded and collects emails and does not require a log in" and "make the installer that points to the main branch for now". It is the **Trial edition** (`docs\Trial-Merge.md`). **Code only, not yet tried with a real submission** (on purpose: a real submission makes a real contact in HubSpot), and the phone check's website calls follow deepcarve.design's code but were tried only against a made-up local site (`docs\trial-key.md`, "Installer trial start").

### Build it

    powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1 -NoFonts -Register

makes `dist\DeepCarveSetup-Trial-Register.exe` (about 1.9 MB; it was `DeepCarveSetup-Register.exe`) next to the small setup. It is the same project built with `-p:RegisterSetup=true -p:DeepCarveEdition=Trial`, which only adds a marker (`src\DeepCarveSetup\register.txt`, built in as `DeepCarve.register`); the program sees the marker and shows the registration window (`src\DeepCarveSetup\RegisterForm.cs`) instead of the sign-in. `make-setup.ps1` checks that it carries **no add-on files**, that the WebView2 DLLs and **WebView2Loader.dll** are inside, and that the marker is there. It carries **no download key** (2026-12-11): the build leaves out the key resource and the code that reads one (`DEEPCARVE_REGISTER_SETUP`; `UpdateKey.cs` and `GitHubReleaseSource.cs` are not compiled in), and after the build `tools\check-no-key.ps1` looks through the file's bytes for each key in `tools\update-key.txt` and `tools\setup-key.txt` (as text, UTF-16 and the embedded form; never printed) and stops the build if one is there ("No download key in DeepCarveSetup-Trial-Register.exe ...").

### What it does

Owner, 2026-12-11: "Remove the also add, and the heads up about the form, and move the form to be the second thing that opens this animation is first". The window opens on the owner's intro animation; then the form. The steps are shown in a bar under the DeepCarve header: **Register, Download, Install, Done** (the animation has no header and no step bar, so it fills the window; the order is `RegisterSteps` in `src\Shared\SetupFlow.cs`, checked by the add-on's SetupFlowSelfTest).

1. **The animation** (6 seconds, no sound): the owner's Motion film (1920x1080, two scenes: four blue bands rise, then gather into the DeepCarve logo, with the word DeepCarve and "Welcome. Let's get you set up." underlined in sky blue), re-created in plain HTML, CSS and script in `src\DeepCarveSetup\Intro\intro.html` from the film's scenes, base.css, shared.js and render functions, with the owner's `Intro\logo.svg`. No Motion runtime and nothing from the network: setup serves the page from memory like the form page (`https://setup.deepcarve.example/intro.html`), with the logo and the font inside it. The words are in **Geist**, built into setup from `ui\fonts\Geist-Variable.woff2` (SIL Open Font License; its text is built in beside it); without it they would be in Segoe UI Variable Display. The film is drawn at 1920x1080 and scaled to fill the window (review, 2026-12-11: scaled to fit, it filled only about half of setup's tall window, with flat bands above and below): the stage's sides are cut off, and all the art (logo, word, welcome line, rule) lies in its middle 800x840, which always stays whole. Only in a window of an odd shape is the rest the ground colour (#F0F7FF), the film's edges fading into it. The still welcome uses the same rule (`IntroStill.Fit`); `--screenshot` checks that the film covers the window with its art whole. A small **Skip** at the top right goes to the end. At the end it holds on its last frame and **Get started** (navy, bottom right) can be pressed, or Enter; before that it is grayed (and it can be pressed anyway after 10 seconds if the page never says it ended). Without the WebView2 runtime: a still welcome (the logo, DeepCarve and the welcome line, drawn) with Get started at once (the form then says WebView2 is missing, as before).
   **Where is CorelDRAW?** CorelDRAW 2026 is looked for in its usual place as before; only when it is not found does a small step come before the form, with the folder box and **Browse** (Continue only for a folder that holds Programs64\CorelDRW.exe). There are no ticks any more: the DeepCarve workspace and the DeepCarve Files shortcuts are always added (as the ticks were by default).
2. **Register.** The owner's HubSpot form, the snippet exactly as given (`HubSpotForm.Snippet` in `src\Shared\SetupFlow.cs`: portal 246566616, form 85b016d9-..., region na2), in a browser inside the setup window. Setup serves the page itself, from memory, at `https://setup.deepcarve.example/register.html` (a name that only exists inside this window), so HubSpot's embed script runs as on a web page. No page file is written to disk, so there is none to swap for a page that says "sent" without HubSpot; the stand-in page is only served to `--screenshot`. Nothing is said above or under HubSpot's form (no heads up, owner 2026-12-11): a line under it shows only while it loads ("Loading the registration form"), when HubSpot refused it and when it was sent. The person types first name, last name, company, phone and email into HubSpot's own form and sends it; **HubSpot keeps the contact**. There is no Download button and no way around the form.
2b. **Check your phone number** (2026-12-11, owner: the phone from the form gets a text code, then the trial key): the form's first name, last name, company, email and phone (passed on by the form page when HubSpot gives them, else typed here) and **Send code**. deepcarve.design texts a code (4 digits asked of Twilio; setup takes 4 to 10, as the website does; setup has no Twilio or HubSpot credentials); the code box, **Confirm**, **Send a new code** (the same number: counted only under the code limits) and **Use a different number** (the website adds the new number to HubSpot; 3 new numbers a day). Too many codes (the website's `429 too_many_codes` with `limit` and `retryAfter`): the phone check stays and says "Too many codes were sent. Try again in N minutes.", counting down, with Send a new code held back until then (a code already texted can still be typed: a wait answered to Use a different number goes back to the code step with the number the code went to); with no `retryAfter`, or one over an hour, the help screen. The number changes (`phone_changes`, review 2026-12-11) never end on the help screen, whatever their `retryAfter` (usually most of a day): the code step stays with the old number, only a new number is held back ("You've changed the number too many times today. A different number can be used in N hours. The code already sent can still be typed, or press Send a new code for the same number."). `make-setup.ps1 -Register` deletes a leftover `dist\DeepCarveSetup-Register.exe` (the earlier name; that build carried the download key). A code the website could not check (Twilio or network trouble, `500 server_error`, no try used) can be confirmed again. A right code gives this computer its trial key and signed answer. No key (no internet, the website closed, one computer per key): **nothing is downloaded**, and the help screen says "Contact DeepCarve: 330 222 8060, support@deepcarve.online" with **Try again** and **Close**. After review (2026-12-11): the signed answer is checked (signature, kind, key, this PC) as soon as it comes, before anything downloads, with the trial public key built in (since 2026-12-11); an answer that fails it ends on the help screen too. The download (the website's link, followed through at most 5 https-only redirects) is installed only when it carries the trial gate `DeepCarve/DeepCarveLicense.dll`; a Full build is deleted and the help screen shows. `src\DeepCarveSetup\RegisterTrial.cs`, `src\Licensing\TrialStart.cs`.
3. **Download.** Once the key is had, the download starts by itself: **only** the link the website gives with the key (`download: {url, sha256, size, version}`: the newest `trial-v` release with a GitHub digest and a size), checked by its size and SHA-256, the same code as the small setup (`SetupFlow` with a Register step in place of the sign-in). No link (`download: null`): the help screen, nothing downloaded. A download that fails, or whose size or SHA-256 does not match (the file is deleted): the help screen; its **Try again** starts the phone check again, which gets a fresh link (GitHub's signed address runs out within minutes).
4. **Install.** If CorelDRAW or DeepCarve Files is open, setup asks to close it and press **Install** (it never closes them). Windows asks for administrator rights once. The same install steps as the other setups (`src\DeepCarveSetup\InstallSteps.cs`, moved out of the setup window for this): the add-on, DeepCarve Files and its shortcuts, the workspace, the Geist fonts. A newer DeepCarve on the PC is said first, with **Install anyway**, as in the small setup.
5. **Done.** What is on the PC now, "Restart CorelDRAW", and the trial key. The key and its signed answer are written to `Documents\DeepCarve\License\trial.json` after the install, where the add-on reads them, so CorelDRAW never asks for it.

No internet, or the form does not load (HubSpot's embed script itself fails, or HubSpot does not say it is ready within 30 seconds): "The registration form could not be loaded. Check the internet connection, then press Try again. Nothing was downloaded." Other scripts HubSpot puts into the page (reCAPTCHA from google.com, which falls back to recaptcha.net by itself) may fail without ending the form, and once the form said it is ready nothing ends it as "not loaded" (review, 2026-12-11). A download that fails after the form was sent: the help screen; **Try again** goes back to the phone check without the form (only in the same run). If the browser inside the window itself could not start (a busy temp folder, a slow first start of WebView2), the animation gives way to the still welcome and the form says it could not be opened; **Try again** then really starts the browser again, on a new temp folder (review, 2026-12-11: the first failure was kept for good; `StartOnce` in `src\Shared\SetupFlow.cs`, checked by SetupFlowSelfTest). Every temp folder is taken out when the window closes.

### How setup knows the form was sent

What this relies on (read 2026-12-11): HubSpot's developer docs, *Global form events* (developers.hubspot.com/docs/api-reference/latest/marketing/forms/global-form-events): forms of the updated editor raise `hs-form-event:on-ready`, `hs-form-event:on-submission:success` and `hs-form-event:on-submission:failed`, with `detail.formId` and `detail.instanceId`, listened for on `window`. HubSpot's own embed script for this portal (js-na2.hsforms.net/forms/embed/246566616.js, only read) raises them as bubbling DOM events on the form's frame element and talks to its frame through a private message channel, not `window.postMessage`. The legacy forms' `postMessage` `{ type: "hsFormCallback", eventName: "onFormSubmitted", id }` (*legacy forms* page) is listened for too, but only from HubSpot's own https origins (hsforms.com, hsforms.net, hubspot.com, hubspot.net).

The page passes setup the event's name, the form id and (for a message) the sender; once the form is sent it also passes the five fields the phone check starts from (first name, last name, company, phone, email, read with HubSpot's `HubSpotFormsV4.getFormFromEvent(e).getFormFieldValues()`; not tried with a real submission). A legacy "sent" message's fields are not passed on. Setup counts a submission only for the owner's form id, and a message only from a HubSpot origin, and only from its own page in that window (`HubSpotForm.Judge`). Checked here without a submission: the real form, loaded only to look at it (`--screenshot`), said `on-ready` for form 85b016d9-... through this path, so the event names, the form id and the page's host work; the "sent" event itself was only raised by the stand-in page.

### What setup keeps

Nothing about the registration: no name, email, "registered" mark or log of it. What the form page passes on for the phone check (five fields) stays in memory and goes only to deepcarve.design. After the install: the trial key and its signed answer, and `restore.json` (trial, the key), in `Documents\DeepCarve\License`. The form's browser data (HubSpot's cookies) is a new temp folder each run (`%TEMP%\DeepCarveSetup-register-<id>`), taken out when setup closes; browser autofill is off. The download lies in `%TEMP%\DeepCarveSetup-download` as for the small setup.

### See the screens without installing

    dist\DeepCarveSetup-Trial-Register.exe --screenshot <folder>

(any of the three setup programs does it) opens each screen for a moment and writes PNGs: the registration setup's animation (at 0.5, 1.5 and 3.0 s and its end at 6.0 s with Get started), the still welcome without WebView2, "Where is CorelDRAW?", the form (stand-in, filled, sent; and the real HubSpot form, only loaded), the phone check (the form's fields, a wrong code, a different number, too many codes with its countdown, too many number changes), the help screen when no key can be had and when too many codes were sent, downloading, installing, done and two problems; the small setup and its sign-in window; the full setup. Nothing is downloaded, installed, signed in or sent; the stand-in page sends nothing. It also checks the page bridge with the stand-in (a "sent" for another form or from a page that is not HubSpot is ignored; the owner's form's "sent" ends the form), that a script failing after the form is ready leaves it open, that no page file is in the temp folder, that setup itself never opens the stand-in, that the animation comes first with Get started grayed until its end, that Get started leads to the real form page in a setup window and that nothing is looked for or downloaded while the form is not sent, that no heads up shows under the form once it is ready, that the install always has the workspace and the shortcuts, and that the registration and sign-in windows fit the screen at 100-225% display scale; it writes what it saw to `check.txt`.

### The other setups are branded too

The small setup (sign in), its sign-in window and the full setup have the same DeepCarve header (the wave mark and wordmark, drawn as vectors from the toolbar's logo, so they are sharp at 100-200% display scale), the step bar (Sign in, Download, Install, Done; the full setup: Options, Install, Done), navy buttons and the DeepCarve icon on the window and the exe (all three exes now carry `src\DeepCarveFiles\app.ico`). What they do did not change.

### Current limits

- **No download key inside** (2026-12-11): the download comes only from deepcarve.design's link, after the phone check. The key no longer stops it being handed out; what is left is trying it against the deployed site (below). The trial public key is built in since 2026-12-11.
- **Not tried against the deployed deepcarve.design**: the phone check, the limits and the download link were tried only against the stand-in site on this PC (`src\Licensing\TrialSignupSelfTest.cs`, which answers as the website's code of 2026-12-11 does); no text was sent and the real HubSpot form was not submitted.
- **Try one real submission yourself first** (a test contact you then delete in HubSpot): this was not done from here, on purpose. Check that the download starts by itself after the form says thank you. If HubSpot shows its thank-you but setup does not move on, the success event did not arrive: say so and it is looked at.
- If the form in HubSpot is set to **redirect** after sending, the redirect is not followed (only setup's page opens in that window); the download still starts from the success event. Links in the form (a privacy note) open in the person's own browser.
- The form is a soft gate, like the sign-in: the form decides when the download starts, but the key in the file does not depend on it.
- The 30-day expiry, the removal and the subscription check are in the Trial edition's add-on (`docs\Trial-Merge.md`), on since the trial public key was built in (2026-12-11): Trial builds now lock after 30 days. Code only, not yet tried in CorelDRAW. The Full edition has none of it.
- The download is the website's link to the newest `trial-v` release with a digest and a size. Until a `trial-v` release is published (`tools\publish-release.ps1 -Edition Trial`, with the owner's OK: section 3), the website answers `download: null` and setup shows the help screen after the key. The same release carries this registration setup as `DeepCarveRegister.exe`, the file the website's download button serves; until then the website has none to hand out.
- Needs Microsoft's WebView2 runtime (Windows 11 has it); without it setup says so before anything is downloaded. Not code signed: SmartScreen warns ("unknown publisher").
- The screens were made at 200% display scale on this PC only; 100% and 150% were not looked at.
- The animation was checked as frames (0.5, 1.5, 3.0 and 6.0 s) and played by itself in the screenshots run; nobody has watched it play in the setup window for smoothness yet. A browser that fails to start and starts on Try again was checked only by the self-test of `StartOnce`, not with a real WebView2 that fails.

## Merging this work

The `updater` branch started from `f4a6ad7`; `main` has moved on (the Pricing work). Merge `main` into it before it goes in, never copy these files over `main`. In `tools\check-build.ps1` keep `PricingSelfTest` and the Pricing docker check from `main` and add `UpdateSelfTest` next to them, then run the build check again (7 OK lines).
