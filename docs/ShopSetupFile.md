# The shop setup file (.dcsetup)

One file that holds a monument shop's DeepCarve setup: every tool setting and tool dialog value,
the engraving types, granite switches, finishes, plot, proof and lettering settings, and the shop
settings. It is for the company file a shop downloads from the DeepCarve site: run the setup
program with the shop setup file beside it, and DeepCarve is set up the shop's way.

The code that reads, checks and applies it is `src\Shared\ShopSetupFile.cs` (with `ShopSetupTypes.cs`,
`ShopSetupFileStore.cs`, `ShopSetupApply.cs` and `ShopSetupSelfTest.cs` beside it), used by both the
add-on (Settings > Shop > Save shop setup… / Load shop setup…) and `DeepCarveSetup.exe`. If this
page and that code ever differ, the code is right and this page must be fixed.

## Where it comes from

- **Settings > Shop > Save shop setup…** in CorelDRAW writes it. The usual name is
  `DeepCarve shop setup.dcsetup`.
- **The DeepCarve site** can put a shop's file in the company download, made from the same format.

## The file

- Plain JSON text, UTF-8, extension `.dcsetup`.
- At most **5 MB**. A bigger file is refused without being read.
- Top level:

```json
{
  "type": "DeepCarve shop setup",
  "format": 1,
  "saved": "2026-12-06T15:04:05Z",
  "savedWith": "DeepCarve for CorelDRAW 0.1.0",
  "settings": {
    "lettering.lot-size": 0.675,
    "lettering.lot-corner": "Bottom right",
    "lettering.engrave-extras": [ "Hand-cut V", "Shape carved" ],
    "shapes.molding-height": 1,
    "shapes.band-section-length": 3,
    "fills.ask-empty": true,
    "panels.defaults": { "Type": "frost", "Hard": 0.09, "Frost": 0.125, "Units": "in" },
    "shop.folder": "\\\\server\\shop\\DeepCarve"
  },
  "addon": { "Autosave": true, "AutosaveMinutes": 5 },
  "timeTracker": { "Enabled": true, "IdleMinutes": 5 },
  "files": { "KeepOnTop": true, "LocalFolder": "S:\\DeepCarve\\Files" },
  "shopFiles": {
    "Lettering/font-sets.json": { "sets": [] },
    "Granite Fills/granite-colors.json": { "groups": [] }
  }
}
```

| Field | Needed | What it is |
|---|---|---|
| `type` | yes | Always the words `DeepCarve shop setup`. Anything else: the file is refused ("This is not a DeepCarve shop setup."). |
| `format` | yes | Whole number, `1` today. A file with a higher number than the program knows is refused with "This shop setup was made by a newer DeepCarve. Update DeepCarve first, then try again." |
| `saved` | no (recommended) | When it was saved, ISO 8601 (UTC). Shown to the user as a date ("The shop setup from December 6, 2026 was applied."). Without it the file still loads; the user is told "This shop setup does not say when it was saved." and the finish message says "The shop setup was applied." |
| `savedWith` | no | Which program wrote it. Only shown, never used. |
| `settings` | yes | The DeepCarve settings, one property per setting, named and valued exactly as in the add-on's settings file (`tools.json`): flat names like `group.name`, values are numbers (inches unless the setting says otherwise), text, true/false, or whole objects and lists for the few settings that are one (`panels.defaults`, `plot.panel`, `shapes.builder`, `engraving.by-color`, `lettering.engrave-extras`, `text.sizes`). The Settings docker lists every setting; its key is the name used here. A value of `null` means "back to the starting value": the PC that loads the file drops its own value for that setting. Save shop setup writes `null` for every setting that is at its starting value on the PC that saved it (not the shop settings folder or the settings kept for one PC only), so a PC that loads the file matches the shop. |
| `ranges` | no | The allowed range of each setting as the program that saved it knew it: `{ "min": 0, "max": 24 }` for a number, `{ "choices": [ ... ] }` for a choice. Setup uses it to leave out values outside the range, as CorelDRAW does with its own ranges. Any other shape is ignored. |
| `addon` | no | The add-on's order drawing autosave: `Autosave` (true/false), `AutosaveMinutes` (1 to 120). |
| `timeTracker` | no | The design time tracker: `Enabled` (true/false), `IdleMinutes` (1 to 60). Only these two; never the time records. |
| `files` | no | DeepCarve Files' own two settings: `KeepOnTop` (true/false) and `LocalFolder` (its local documents folder, empty = the usual folder). |
| `shopFiles` | no | The shop's list files, each one's whole JSON under its fixed name. Only these four names are used; any other name is ignored: `Lettering/font-sets.json` (font sets), `Lettering/font-groups.json` (font groups), `Lettering/font-minimums.json` (smallest size per font), `Granite Fills/granite-colors.json` (granite color groups). See "Shop files" below. |

## What is never in it

Save shop setup leaves these out, and Load shop setup and setup ignore them if a file has them:

- The DeepCarve sign-in: no token, no cookies, no email, no user name. DeepCarve Files signs in on
  its own; that sign-in is not in the file either.
- Window places and sizes, recent files, the last-opened or last-chosen items (the `*-last` keys,
  `fills.favorites`, `fills.thumb`, `fills.open-colors`, `shapebuilder.last-sizes`,
  `shapebuilder.placed`, `paths.deepcarve-before`), the old `lettering.count-spaces/commas/periods`.
- Values of tools that were taken out (2026-12-06, T10): Save shop setup only writes keys the add-on still
  uses, that is the registered settings, `lettering.engrave-extras`, and keys its own code names (tool starting
  values and dialog values). So `plot.weed-margin`, `plot.inscription-margin`, `paths.artwork`, `paths.inserts`
  and the like stay out even when an old `tools.json` still has them (`ToolSettings.IsKnownKey`).
- Caches and logs (`tools.shop-cache.json`, `addon.log`), and the records of proofs, plot files,
  DeepCarve Files and design time (`proofs.json`, `plots.json`, `files.json` records, `time.json` records).
- Folders inside the Windows profile of the person who saved it (`C:\Users\<name>\…`): they would be
  wrong on another PC, so on the new PC those settings keep their usual folder. Folders somewhere
  else (a network share like `\\server\shop\DeepCarve`, another drive like `S:\DeepCarve`) are kept.

## How it is read (safe on any file)

- Bigger than 5 MB, not JSON, the wrong `type`, or a newer `format`: refused with a plain message,
  nothing changed.
- Names it does not know are ignored (a file from a newer DeepCarve still loads what this one knows).
- A setting name is only a name: it is never used as a file or folder name, so no value can write
  anywhere but the DeepCarve settings files of the Windows user.
- Only the settings files are written: the add-on's settings (`tools.json`, `settings.json`, the
  settings part of `time.json`) and DeepCarve Files' `files.json`, all under
  `%LOCALAPPDATA%\DeepCarveForCorel`, plus the four shop files named above (only those names), and
  the shop settings file when CorelDRAW saves Whole shop settings (see below).
- A value outside a setting's allowed range, or not one of its choices, is left out. CorelDRAW uses
  its own ranges; setup uses the file's `ranges` (when the file has none, setup checks only the
  `addon` and `timeTracker` ranges).
- A shop file is only written when its folder (the shop settings folder, or the DeepCarve folder this
  PC already uses) is there and can be reached. That folder is never made by a shop setup (only the
  `Lettering` or `Granite Fills` folder inside it); a shop file that can't be written is left out
  and counted ("1 shop file is not written: the shop folder can't be reached"), and the other
  settings are still applied.
- A settings file on this PC that can't be read (`time.json`, `settings.json` or `files.json`)
  only leaves its own part out, and says so. A `tools.json` that can't be read stops the whole
  shop setup (it is never written over).
- When nothing would change, nothing is written and no backup is made.

## Shop files

The four `shopFiles` are written under the shop settings folder when the setup (or this PC) has one,
else under the DeepCarve folder (`paths.deepcarve`, else `Documents\DeepCarve`), in its `Lettering`
or `Granite Fills` folder. A copy the shop settings folder already has is kept (the shop's own list
wins); a copy kept on this PC is replaced, after it is saved in the backup.

## How it is applied

The same in CorelDRAW (Load shop setup…) and in setup:

1. It says what it will change in plain words: how many settings, and from which date.
2. Before anything is changed, a dated backup is saved next to the settings, in the folder
   `%LOCALAPPDATA%\DeepCarveForCorel\Settings before shop setup yyyy-MM-dd HH-mm-ss`. It holds
   `backup.json` (each value the setup changes, as it was) and copies of `tools.json`,
   `settings.json` and `files.json`.
3. Merge: every value in the file replaces the current one; settings that are not in the file are
   kept as they are.
4. **Settings > Shop > Put back the settings from before** brings back only the values the setup
   changed (anything changed since, like design time records, is kept) and removes shop files the
   setup wrote if they were not changed since. `backup.json` says where the tool values came from
   (`"toolsWhere": "pc"` when setup made it: this PC's own `tools.json`; `"inUse"` from CorelDRAW): a
   backup setup made is put back into this PC's own `tools.json` only, never into the shop settings
   file, so it can't change the shop's settings for every PC.
5. CorelDRAW asks to close DeepCarve Files first when the shop setup (or the backup) holds DeepCarve
   Files' settings, since DeepCarve Files saves its settings when its window closes.

Settings shared through a shop settings folder (Settings > Shop > Shop settings folder) still come
from that folder first, as always: the shop's shared file wins over what one PC has. In CorelDRAW,
Load shop setup saves the Whole shop settings in the shop settings file when a shop folder is set,
for every PC of the shop (unless the file sets a different shop folder: then they stay on this PC
and the new folder's values win). Setup only writes the Windows user's own files.

## Setup (DeepCarveSetup.exe)

- After the add-on is installed, setup looks for a shop setup file:
  1. a `.dcsetup` file given on the command line (`DeepCarveSetup.exe "DeepCarve shop setup.dcsetup"`,
     or a file dropped on the setup program), else
  2. a `*.dcsetup` file in the same folder as `DeepCarveSetup.exe`: `DeepCarve shop setup.dcsetup`
     when it is there, else the newest one.
- When it finds one, the setup window shows **Apply the shop setup** with the date (checked, unless
  several shop setup files are next to setup and none was named on the command line: then the person
  ticks it on purpose), and says when a file can't be used and why.
- When the shop settings folder already has a settings file, setup says how many settings come from
  it ("12 settings come from the shop settings folder, which every PC of the shop uses"): those values
  win in CorelDRAW over the ones setup wrote for the user.
- It applies it for the Windows user who runs setup, the same way as Load shop setup (backup first,
  then the merge), and the finish message says "The shop setup from December 6, 2026 was applied."
- When setup runs as another Windows account than the one signed in (Run as administrator with
  another user's password), the shop setup is not applied, like the workspace and fonts.

**For the site download:** put `DeepCarveSetup.exe` and the shop's `.dcsetup` file in the same
folder of the download (for example one zip with both). The shop unzips it and double-clicks
`DeepCarveSetup.exe`; nothing else is needed. Run it once for each Windows user who designs.
