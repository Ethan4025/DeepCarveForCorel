# Builds dist\DeepCarveSetup.exe: one file that installs the add-on (and, if wanted, the DeepCarve
# workspace) on another PC with CorelDRAW 2026.
#
#   powershell -ExecutionPolicy Bypass -File tools\make-setup.ps1
#   (-MlcFonts <folder> takes the MLC monument fonts from another folder; -NoFonts builds a setup
#   without them on purpose. Without -NoFonts the build stops when no MLC fonts are found; see docs\Fonts.md)
param([string]$MlcFonts = '', [switch]$NoFonts)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root   = Split-Path $PSScriptRoot -Parent
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
$addon  = Join-Path $root 'dist\DeepCarve'
$setup  = Join-Path $root 'src\DeepCarveSetup'
$zipFile = Join-Path $setup 'payload.zip'

# 0. the MLC monument fonts (licensed by the shop) and their license papers. Looked for first, so a
# missing font folder stops the build before anything is built or emptied. Only that one folder, only
# fonts and the papers; the source folder is only read, never changed.
if (-not $MlcFonts) {
  $MlcFonts = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'DeepCarve\Fonts\MLC57'
}
$fontFiles = @()
if (-not $NoFonts -and (Test-Path -LiteralPath $MlcFonts -PathType Container)) {
  $fontFiles = @(Get-ChildItem -LiteralPath $MlcFonts -File | Where-Object {
    $_.Extension -in '.ttf', '.otf' -or $_.Name -like '*License*' -or $_.Name -like '*Read Before*' })
}
$fontCount = @($fontFiles | Where-Object { $_.Extension -in '.ttf', '.otf' }).Count
if ($fontCount -eq 0 -and -not $NoFonts) {
  throw "No MLC fonts found in $MlcFonts. Put the fonts there, give their folder with -MlcFonts <folder>, or add -NoFonts to build a setup without them."
}

# 0b. the read-only update key (owner, 2026-12-09): tools\update-key.txt -> src\DeepCarveForCorel\obj\update.key, which
# the add-on build embeds. Without the key file the setup is built with updates off. Never prints the key.
& (Join-Path $PSScriptRoot 'make-update-key.ps1')

# 1. the add-on, as it is in the source now, and DeepCarve Files (DeepCarveFiles.exe) beside it
# (a DeepCarve Files started from dist keeps DeepCarve.dll open, and the build could not replace it)
$open = Get-Process -Name 'DeepCarveFiles' -ErrorAction SilentlyContinue |
  Where-Object { -not $_.Path -or $_.Path.StartsWith($addon, [StringComparison]::OrdinalIgnoreCase) }
if ($open) { throw 'DeepCarve Files is running from dist\DeepCarve. Close it, then run this again.' }
# built from nothing each time: a file the add-on no longer has (removed 2026-12-06 and later) never goes into the setup.
# Only the build folder dist\DeepCarve is emptied; its full path is checked first.
if ((Test-Path -LiteralPath $addon) -and ([IO.Path]::GetFullPath($addon) -eq [IO.Path]::GetFullPath((Join-Path $root 'dist\DeepCarve')))) {
  Remove-Item -LiteralPath $addon -Recurse -Force
}
& $dotnet build (Join-Path $root 'src\DeepCarveForCorel') -c Release -o $addon --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The add-on did not build.' }
& $dotnet build (Join-Path $root 'src\DeepCarveFiles') -c Release -o $addon --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'DeepCarve Files did not build.' }

# 1b. the MLC monument fonts (found in step 0), in Fonts\MLC beside the add-on, so they go into the
# setup payload with it.
$fontsOut = Join-Path $addon 'Fonts\MLC'
if (Test-Path -LiteralPath $fontsOut) { Remove-Item -LiteralPath $fontsOut -Recurse -Force }   # nothing left from an older build
if ($fontCount -gt 0) {
  New-Item -ItemType Directory -Path $fontsOut -Force | Out-Null
  foreach ($f in $fontFiles) { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $fontsOut $f.Name) -Force }
  "MLC fonts: $fontCount fonts and $($fontFiles.Count - $fontCount) license papers from $MlcFonts"
} else {
  Write-Warning 'Building without the MLC fonts (-NoFonts), so the setup will not carry them.'
}

# 1c. the Geist fonts the proofs use (vercel/geist-font v1.9.2, SIL Open Font License) and OFL.txt, from
# tools\fonts\Geist into Fonts\Geist beside the add-on. Setup installs them for the Windows user every time
# (fonts already on the PC are skipped); proofs use Arial on a PC without them.
$geistIn  = Join-Path $PSScriptRoot 'fonts\Geist'
$geistOut = Join-Path $addon 'Fonts\Geist'
if (Test-Path -LiteralPath $geistOut) { Remove-Item -LiteralPath $geistOut -Recurse -Force }   # nothing left from an older build
$geistFiles = @(Get-ChildItem -LiteralPath $geistIn -File -ErrorAction SilentlyContinue |
  Where-Object { $_.Extension -eq '.ttf' -or $_.Name -eq 'OFL.txt' })
$geistCount = @($geistFiles | Where-Object { $_.Extension -eq '.ttf' }).Count
if ($geistCount -gt 0) {
  if (-not ($geistFiles | Where-Object { $_.Name -eq 'OFL.txt' })) { throw "OFL.txt (the Geist license) is missing from $geistIn." }
  New-Item -ItemType Directory -Path $geistOut -Force | Out-Null
  foreach ($f in $geistFiles) { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $geistOut $f.Name) -Force }
  "Geist fonts: $geistCount fonts and OFL.txt from $geistIn"
} else {
  Write-Warning "No Geist fonts found in $geistIn, so the setup will not carry them (proofs will use Arial)."
}

# 1d. never Monu-Cad's own files (Import Monu-Cad, 2026-12-08): the customer's Monu-Cad fonts and drawings are only read
# where Monu-Cad is installed. The reader is compiled into DeepCarve.dll and its help page ships with the ui folder, so
# nothing else is added here; this only stops a build that would carry a Monu-Cad font, font list, drawing or emblem.
$monuCad = @(Get-ChildItem $addon -Recurse -File | Where-Object { $_.Extension -in '.mcd', '.mcc', '.fnt' -or $_.Name -like 'Mcfonts.lst*' })
if ($monuCad.Count -gt 0) { throw "Monu-Cad files must never go into the setup: $(($monuCad | ForEach-Object { $_.Name }) -join ', ')" }

# 2. what the setup program carries: the add-on folder and the workspace script
if (Test-Path $zipFile) { Remove-Item $zipFile -Force }
$zip = [System.IO.Compression.ZipFile]::Open($zipFile, 'Create')
try {
  $files = Get-ChildItem $addon -Recurse -File
  foreach ($f in $files) {
    $name = 'DeepCarve/' + $f.FullName.Substring($addon.Length + 1).Replace('\', '/')
    [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $name, 'Optimal')
  }
  [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $PSScriptRoot 'make-workspace.ps1'), 'make-workspace.ps1', 'Optimal')
} finally { $zip.Dispose() }
# 2b. payload.zip's SHA-256, embedded beside it: setup checks its own files before installing (owner, 2026-12-09)
$payloadSha = (Get-FileHash -LiteralPath $zipFile -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $setup 'payload.sha256'), $payloadSha)

# 3. the setup program
$out = Join-Path $root 'dist\setup-build'
& $dotnet build $setup -c Release -o $out --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The setup program did not build.' }
Copy-Item (Join-Path $out 'DeepCarveSetup.exe') (Join-Path $root 'dist\DeepCarveSetup.exe') -Force
Remove-Item $out -Recurse -Force
"Made $(Join-Path $root 'dist\DeepCarveSetup.exe') with $($files.Count) add-on files"
