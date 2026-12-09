# MLC monument fonts in the DeepCarve setup

## What is shipped

- Every MLC lettering font (`.ttf` / `.otf`) from the shop's licensed MLC set (89 TrueType fonts in the
  2024 set: Roman, Gothic, Outline, Script, Vermarco and other monument styles, in their size cuts).
- The two papers that come with them: `MLC_License.pdf` and `Read Before Installation.rtf`.
- Nothing else: no other vendors' fonts, nothing from any other folder.

## Where they come from (build PC)

`tools\make-setup.ps1` copies them from
`Documents\DeepCarve\Fonts\MLC57` (read only: nothing there is changed or deleted).
Another folder can be given with `-MlcFonts <folder>`. Only files directly in that folder are taken:
font files, plus files whose names contain "License" or "Read Before".

They land in `dist\DeepCarve\Fonts\MLC`, and from there go into the setup payload with the rest of the
add-on (`DeepCarve/Fonts/MLC/...` in `payload.zip`). The add-on copy in CorelDRAW's
`Programs64\Addons\DeepCarve\Fonts\MLC` therefore also holds the fonts and the license papers.

If the folder is missing or holds no fonts, the script stops before it builds anything. To build a
setup without fonts on purpose, add `-NoFonts`; the setup then shows the font option grayed out.

## Where they are installed (shop PC)

The setup window has an **Install the MLC monument fonts** option (on by default). It installs for the
Windows user who runs setup, with no administrator rights:

- the font file goes to `%LOCALAPPDATA%\Microsoft\Windows\Fonts`;
- it is registered under `HKCU\Software\Microsoft\Windows NT\CurrentVersion\Fonts` as
  `"<full font name> (TrueType)"` (or `(OpenType)` for PostScript-outline fonts) = full file path;
- it is loaded for the current session and running programs are told the font list changed
  (`WM_FONTCHANGE`), so a restart is not needed (CorelDRAW is closed during setup anyway).

A font is skipped when it is already on the PC: the same full name is registered for the machine, the same
file name and size is in `C:\Windows\Fonts`, the same full name is already registered for this user and
its file exists, or any font entry for this user (whatever it is called; other installers often use the
file name, e.g. `MLCArt-LineCR-Outlined (TrueType)`) points to a file with the same name and size. In
that last case setup never adds a second entry for the same file. One font that cannot be installed is
reported by name and never stops the others or the rest of setup. The progress box shows a line such as
`Fonts: 3 installed, 86 already on this PC.` (on a PC where the fonts were already installed by another
tool, nearly all are counted as already on this PC), and the final message says the MLC fonts are ready in
CorelDRAW's font list.

Fonts need no administrator rights, so they are installed even when the add-on copy fails or the
administrator prompt is refused (the workspace and shortcuts still need the add-on).

Setup never removes fonts. To remove them, use Windows Settings > Personalization > Fonts.

Fonts are per user: on a PC with several Windows users, each runs setup once (signed in as themselves).
If setup was started as another account than the signed-in one, the fonts are not installed (the same rule
as the workspace and shortcuts).

## License

The shop holds a license for the MLC monument font set and asked for it to be shipped with the add-on for
its own PCs. The license and the vendor's install notes travel with the fonts (`MLC_License.pdf`,
`Read Before Installation.rtf` in `Fonts\MLC`); read them for the terms. Do not pass this setup program to
anyone outside the licensed shop.

# Geist and Geist Mono (screens and proofs)

## Where they come from

Geist and Geist Mono are from the official `vercel/geist-font` release **v1.9.2**, under the
**SIL Open Font License 1.1** (OFL-1.1). The files were downloaded once from that release and checked
(SHA-256) before they were put in the project. The license (`OFL.txt`) travels with every copy:

- `ui\fonts\Geist-Variable.woff2`, `ui\fonts\GeistMono-Variable.woff2`, `ui\fonts\OFL.txt`: the screens.
- `tools\fonts\Geist\Geist-Regular.ttf`, `-Medium.ttf`, `-SemiBold.ttf`, `-Bold.ttf`, `OFL.txt`: installed
  in Windows by setup, for the proofs drawn in CorelDRAW.

The OFL lets the fonts be bundled and passed on with the add-on, as long as the license goes with them
and the fonts are not sold by themselves.

## The screens (dockers and DeepCarve Files)

Every page loads Geist and Geist Mono from `ui\fonts` with `@font-face` rules (weights 100 to 900,
`font-display: swap`): `ui\app.css` for the order docker, Settings, Tools and DeepCarve Files (the same
`index.html` on the same `https://deepcarve.local` folder mapping), and `ui\shapebuilder\sb-theme.css` for
the Shape Builder. Nothing is loaded from the internet, so the screens look the same in a shop with no
internet. Until the font loads (or if it cannot), the page uses the system font. The Shape Builder's
Content-Security-Policy allows fonts from its own folder (`font-src 'self' https://deepcarve.local`); the
other pages have no policy. `ui\fonts` goes into the build with the rest of `ui\` (the `ui\**` rule in
`DeepCarveForCorel.csproj`), so it is in `dist\DeepCarve\ui\fonts` and in the setup.

## Installed by setup (proofs)

`tools\make-setup.ps1` copies `tools\fonts\Geist` (the four `.ttf` files and `OFL.txt`) into
`dist\DeepCarve\Fonts\Geist`, so they go into the setup payload (`DeepCarve/Fonts/Geist/...`) and into the
add-on copy in CorelDRAW's `Programs64\Addons\DeepCarve\Fonts\Geist`. If `OFL.txt` is missing there, the
script stops.

Setup installs them every time the add-on is installed (there is no option to turn it off), for the signed-in
Windows user, the same way as the MLC fonts: no administrator rights, `%LOCALAPPDATA%\Microsoft\Windows\Fonts`
plus the HKCU font entry, and a font already on the PC is skipped. The progress box shows a line such as
`Geist fonts for the proofs: 4 installed, 0 already on this PC.` A Geist font that cannot be installed is
reported but is not a setup problem: proofs in CorelDRAW prefer Geist and use Arial when it is not installed.
If setup was started as another account than the signed-in one, Geist is not installed and setup says so.
