# DeepCarve updater: binding implementation spec

Owner, 2026-12-09: check the private releases repo each time CorelDRAW opens; "Ask, install on close". Beta now: every installed round is a prerelease.

Write code that would also compile as C# 7.3 (Directory.Build.props says LangVersion 9.0). Comments cite "owner, 2026-12-09". The key never appears in code, logs, git, page messages or user-facing errors.

## 1. Files

New, `src\DeepCarveForCorel\Updates\`:
- `ReleaseInfo.cs`: fields Version, Channel, File, Sha256, Notes, Date, Size. `static ReleaseInfo Parse(string json, out string error)` requires a version, file "DeepCarveSetup.exe", a 64-hex sha256 and size > 0.
- `UpdateVersion.cs`:
  - `Compare(a, b)` compares part by part, ignores a leading "v" and anything after "+" or "-", and treats missing parts as 0.
  - `Current()` takes over the About logic from `DeepCarveMenu.cs:186-200`, which then calls it.
- `IUpdateSource.cs`: `Name`, `Task<FoundRelease> FindNewestAsync(string channel, CancellationToken)` and `Task DownloadAsync(FoundRelease, string assetName, Stream target, IProgress<long>, CancellationToken)`. `FoundRelease` holds Tag, Version, Prerelease, Info (ReleaseInfo), AssetId and AssetSize.
- `GitHubReleaseSource.cs`, for the repo `Ethan4025/DeepCarveForCorel-Releases`:
  - Lists with `GET https://api.github.com/repos/{repo}/releases?per_page=30`.
  - Headers: `Authorization: Bearer <key>`, `Accept: application/vnd.github+json`, `X-GitHub-Api-Version: 2022-11-28`, `User-Agent: DeepCarveForCorel/<version>`.
  - Skips drafts. Channel "beta" takes prereleases and full releases; "stable" takes full releases only. It picks the highest `v<version>` tag that has both `DeepCarveSetup.exe` and `release.json`.
  - Assets come from `GET /repos/{repo}/releases/assets/{id}` with `Accept: application/octet-stream` and a handler set to `AllowAutoRedirect = false`. On a 302 it fetches `Location` without the Authorization header, because the storage host rejects a second auth.
  - `release.json` must have the same version as the tag, and its size must equal the exe asset size.
  - The pure `static string PickNewest(string releasesJson, string channel)` makes this testable.
  - TLS 1.2 as in `DeepCarveSession`. Timeouts: 30 s for API calls, 15 min for the exe.
- `DeepCarveSource.cs`: stub for deepcarve.online; `FindNewestAsync` returns null.
- `UpdateKey.cs`: `Read()` loads the resource `DeepCarve.update.key`, checks the magic `DCK1` and XORs the rest with a fixed 32-byte pad. A missing or bad key gives null.
- `UpdateService.cs`: the static service in sections 3 and 4.
- `src\DeepCarveForCorel\Tools\UpdateSelfTest.cs`: namespace `DeepCarve.Corel.Tools`, `static List<string> SelfTest()`.
- `src\Shared\UpdateArgs.cs`: `WaitPid`, `Quiet`, `Log` and `static Parse(string[])`. If `src\Shared` is not already compiled into the setup, link it in the setup csproj and in the check-build setup project.

Also new: `ui\settings-updates.js` (loaded before `settings.js`), `ui\help\updates.md`, `tools\make-update-key.ps1`, `tools\publish-release.ps1` and `docs\Updates.md`. Edits to existing files are named below.

## 2. The key

- The owner saves the key in `tools\update-key.txt`, which is git-ignored.
- `tools\make-update-key.ps1` writes `src\DeepCarveForCorel\obj\update.key`: "DCK1" followed by the UTF-8 key XORed with the same pad. It prints only "Update key: embedded" or "Update key: not found, updates will be off". `make-setup.ps1` and `publish-release.ps1` run it before building.
- `DeepCarveForCorel.csproj` embeds it with `<EmbeddedResource Include="obj\update.key" LogicalName="DeepCarve.update.key" Condition="Exists('obj\update.key')" />`. check-build never embeds it.
- Without a key there is no source, and the log says "Updates: off (no key in this copy)". Settings shows "Updates are not set up on this copy." and Check now is disabled.
- Honest limit: this is light obfuscation. Anyone with the add-on can extract the key and download installers. The key cannot read the code repo or write anything.

## 3. Check on start

- `UpdateService.EnsureStarted()` runs once per process (guarded with `Interlocked`). It is called from the `ToolsToolbarHost` constructor after `DockerUI.UseAddonFolder()`, and from `AddonRuntime.EnsureStarted()`.
- It runs `Task.Run`, waits with `Task.Delay(25 s, token)`, then calls `CheckAsync(auto: true)`. It never touches the UI thread and never throws (errors are caught and logged). The token is cancelled on `ProcessExit`.
- It skips the check when `UpdatesCheckOnStart` is false or the key is missing. If `pending.json` names a waiting installer that is still alive, it raises the "waiting" state instead of checking.
- `PickSource(key, sourceSetting)` chooses the source:
  - key present and "github": GitHubReleaseSource
  - key present and "deepcarve" (later): DeepCarveSource
  - no key: null
- Results are stored in settings and announced through `event Action<UpdateState> StateChanged`. `UpdateState` holds State (none, checking, ready, downloading, waiting, error or off), Version, Notes, Message and Percent.
- New `AddonSettings` keys: `UpdatesCheckOnStart` (true), `UpdatesChannel` ("beta"), `UpdatesSource` ("github"), `UpdatesLastCheckUtc` (ISO) and `UpdatesLastResult` (plain English).
- "Later" stores nothing, so the note returns on the next CorelDRAW start.

## 4. Download and hand-off (add-on)

The folder is `Documents\DeepCarve\Updates` (MyDocuments), never `%LOCALAPPDATA%`. CorelDRAW is MSIX-virtualized, so its AppData writes are invisible to an installer running outside the package. Documents and Program Files are not redirected.

`UpdateService.InstallAsync()`:
1. Stream `DeepCarveSetup.exe` to `DeepCarveSetup-<ver>.exe.part`, computing SHA-256 as it goes, with progress shown in the note.
2. Check the size and SHA-256 against release.json. On a mismatch, delete the file and show "The downloaded update did not match its check code, so it was deleted and nothing was installed."
3. Rename the file to `DeepCarveSetup-<ver>.exe`. Delete older setups and `cancel.flag`.
4. Start the setup with `UseShellExecute = true`, `Verb = "runas"` and the arguments `/waitpid <CorelPid> /quiet /log "<Updates>\update.log"`.
   - The single admin prompt appears on Update. Windows starts the elevated process itself, outside the CorelDRAW package, so it survives Corel closing.
   - `/log` carries the user's Documents path (an admin account typed at the prompt may have other folders).
   - Windows error 1223 shows "Windows did not give permission, so the update was not installed. Click Update to try again."
5. Write `pending.json` with `{version, pid, installerPid, startedUtc}` and set the state to "waiting".

The add-on never closes CorelDRAW and never touches the user's documents.

## 5. Installer (`src\DeepCarveSetup`)

- `Program.Main`: when `UpdateArgs` has `WaitPid > 0` and `Quiet`, return `Installer.QuietUpdate(...)` before any window opens. `--copy` and the interactive mode stay as they are.
- New payload check for both modes:
  - `make-setup.ps1` writes `src\DeepCarveSetup\payload.sha256`, which the csproj embeds as `payload.sha256`.
  - `OpenPayload` hashes `payload.zip`. On a mismatch it refuses with "The installer is damaged. Download it again."
  - A missing hash file is refused in /quiet mode and only logged in interactive mode.
- `QuietUpdate` writes each step to the log:
  1. Write `start <ver> waitpid=<pid>`. If that process exists and is `CorelDRW`, call `WaitForExit()`.
  2. Then poll every 5 s until no `CorelDRW` or `DeepCarveFiles` process is running. After 24 h write `gave up: CorelDRAW still open` and stop.
  3. Each poll also looks for `cancel.flag` beside the log. If it is there, write `cancelled` and exit 0.
  4. Write `CorelDRAW closed`, then run `FindCorel`.
  5. Copy the whole `Addons\DeepCarve` folder to `Documents\DeepCarve\Updates\Backup\<oldver>` (next to the log). The backup must not go under Addons, because CorelDRAW would load a second `CorelDrw.addon`. Keep only the newest backup. Write `backup ok <N files>`.
  6. Run the existing `Extract` (it keeps its per-file rollback), `RemoveOldFiles` and `WriteInstalledList`. Write `copied <N> files`.
  7. On any exception, delete `Addons\DeepCarve` and copy the backup back. Write `restored backup after error: <message>` and exit 1.
  8. Write `done <ver>`, delete `pending.json` and exit 0.
- Quiet mode skips the workspace, fonts, shortcuts, shop setup and the WebView2 install; if WebView2 is absent it only logs `WebView2 missing`. It never touches `%LOCALAPPDATA%\DeepCarveForCorel` or any other part of `Documents\DeepCarve`.
- At the next start, if update.log ends with an error, the add-on shows "The last update did not install. The previous version is still in place. See Documents\DeepCarve\Updates\update.log."

## 6. Messages

- DeepCarve window, host to page: `{type:"update", state, version, notes, message, percent}`. `WindowDocker.Post` sends it from `StateChanged`, on the dispatcher.
- DeepCarve window, page to host: `{type:"update", act:"install"|"later"|"notes"|"cancel"}`, handled by a new case in `WindowBridge`. "cancel" writes `cancel.flag`.
- Settings actions in `SettingsDocker` (and `WebBridge` if it filters actions):
  - `updates.status` returns `{setUp, version, channel, checkOnStart, lastCheck, lastResult, state, available}`.
  - `updates.checkNow` runs a check and returns the same object.
  - `updates.set {checkOnStart}` saves the setting.
  - Add the last two to the list of calls that change things.
  - `SettingsBridge` adds `updates = UpdateService.Status()` next to `shopSetup`.
- Orders docker: one toast per session, "DeepCarve <ver> is ready. Open the DeepCarve window to update."

## 7. Exact UI words

DeepCarve window, new `#noteUpdate` `.wnote` after `#noteBusy`:

| State | Text | Buttons |
|---|---|---|
| ready | "DeepCarve <ver> is ready." | Update, Later, What's new |
| downloading | "Downloading DeepCarve <ver>... <n>%" | none |
| waiting | "DeepCarve <ver> will install when you close CorelDRAW. Save your work as usual." | Cancel update |
| error | the error message | close (x) |

What's new expands the notes as escaped plain text, or "No notes for this update."

Settings (`settings-layout.js`): add a group "About and updates" with `{special:"updates"}` in the last tab. Rows: "DeepCarve version <ver> (beta)"; toggle "Check for updates when CorelDRAW opens"; button "Check now"; "Last check: <local date time>: <result>". Results: "Up to date." / "DeepCarve <ver> is ready. Use the note in the DeepCarve window to update." / "Could not reach the update server." / "Updates are not set up on this copy."

## 8. Log lines

`Log.cs`, each prefixed `Updates: `: `off (no key in this copy)`, `checking <channel> from <source>`, `up to date (<ver>)`, `<ver> is ready`, `check failed: <HTTP status or exception type>`, `downloaded <ver> (<bytes> bytes, sha256 ok)`, `sha256 mismatch, file deleted`, `installer started, waiting for CorelDRAW (pid <n>)`, `admin permission refused`. Headers are never logged.

## 9. `tools\publish-release.ps1`

Parameters: `[-Bump patch|none] [-Notes <text>] [-NoFonts] [-AllowNoKey] [-WhatIf]`.

1. Bump 0.1.N to 0.1.N+1 in Directory.Build.props.
2. Stop if `tools\update-key.txt` is missing, unless `-AllowNoKey` is given.
3. Run `check-build.ps1 -Name release` and require 7 OK lines.
4. Run `make-setup.ps1`.
5. Write `dist\release.json`: `{version, channel:"beta", file, sha256, size, date (UTC ISO), notes}`.
6. Run `& "C:\Program Files\GitHub CLI\gh.exe" release create v<ver> dist\DeepCarveSetup.exe dist\release.json --repo Ethan4025/DeepCarveForCorel-Releases --prerelease --title "DeepCarve <ver> (beta)" --notes <notes>`.

After beta, `-Channel stable` drops `--prerelease`, and each release needs the owner's approval.

`-WhatIf` changes nothing, builds nothing and skips gh; it prints the planned version, commands and release.json (existing exe, or "(not built)"). This job tests only `-WhatIf`.

## 10. Self-tests (`UpdateSelfTest`, no network; add the name to check-build line 59, still 7 OK lines)

- **Version compare:** 0.1.10 > 0.1.9; "v0.1.2" == "0.1.2" == "0.1.2+abc"; "0.1" == "0.1.0".
- **release.json parse:** a valid file; missing sha256; a sha256 of the wrong length; the wrong file name.
- **SHA-256 check:** "abc" gives `ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad`; a wrong size is rejected.
- **`PickNewest`:** drafts ignored; beta takes the highest prerelease; stable skips prereleases; a release missing an asset is skipped.
- **Source selection:** no key gives null, with setUp false and "Updates are not set up on this copy."; github and deepcarve give the matching source.
- **Key:** the obfuscation round-trips; a bad magic gives null.
- **Arguments:** `UpdateArgs.Parse("/waitpid 123 /quiet /log x")`.

## 11. Docs

`ui\help\updates.md` (group "Settings and tips", in index.json): the note, install on close, log location, turning the check off.

`docs\Updates.md` (owner): GitHub > Settings > Developer settings > Fine-grained tokens; only Ethan4025/DeepCarveForCorel-Releases; Contents: Read-only, nothing else; set an expiry. Save as one line in `tools\update-key.txt`. Publish with `publish-release.ps1`; ship a new build before the key expires. The honest limits from section 2.
