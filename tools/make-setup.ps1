# Builds the add-on folder dist\DeepCarve and the setup program for another PC with CorelDRAW 2026.
#
#   powershell -ExecutionPolicy Bypass -File tools\make-setup.ps1
#       dist\DeepCarve            the add-on folder with DeepCarve Files, as before
#       dist\DeepCarveSetup.exe   the small setup, the file for the website (owner, 2026-12-10): no add-on files
#                                 inside. It shows the DeepCarve sign-in, and only after DeepCarve confirms the
#                                 sign-in it downloads the newest release and installs it.
#   powershell -ExecutionPolicy Bypass -File tools\make-setup.ps1 -Full
#       also dist\DeepCarveSetup-Full.exe: the setup that carries the add-on files itself (what
#       dist\DeepCarveSetup.exe was until 2026-12-10). No sign-in, no internet needed. tools\publish-release.ps1
#       publishes it as the DeepCarveSetup.exe of a release: it is what the add-on's updater and the small setup download.
#   powershell -ExecutionPolicy Bypass -File tools\make-setup.ps1 -NoFonts -Register
#       also dist\DeepCarveSetup-Trial-Register.exe: the registration setup (owner, 2026-12-11, for the convention): no add-on
#       files inside, no DeepCarve sign-in, and NO download key. It shows its own registration form and the phone check;
#       deepcarve.design then gives the trial key with a download link (size and SHA-256), which is the only thing it
#       downloads. After the build tools\check-no-key.ps1 looks through the file for the download keys (never printed)
#       and stops the build if one is inside. tools\publish-release.ps1 -Edition Trial builds it from the same commit and
#       publishes it as DeepCarveRegister.exe in the trial-v<version> release (the file download.deepcarve.design serves).
#   powershell -ExecutionPolicy Bypass -File tools\make-setup.ps1 -Edition Trial -Full -NoFonts
#       the Trial edition (src\Directory.Build.props, docs\Trial-Merge.md) from the same commit: dist\DeepCarve-Trial (the
#       add-on with the trial gate DeepCarveLicense.dll and its helper) and dist\DeepCarveSetup-Trial-Full.exe, the setup that
#       carries it (tools\publish-release.ps1 -Edition Trial publishes it as DeepCarveSetup-Trial.exe in a trial-v<version>
#       release). No small sign-in setup for the Trial edition: its website file is the registration setup below.
#   The Trial edition carries NO GitHub key (owner, 2026-12-12: DeepCarveSetup-Trial.exe goes to anyone who registers):
#       no key is written or embedded for it, and tools\check-no-key.ps1 checks DeepCarve.dll, DeepCarveLicense.dll and
#       the helper, and (with -Full) dist\DeepCarveSetup-Trial-Full.exe and every file inside its payload.zip; a key
#       anywhere stops the build. Its updates and the restore come from deepcarve.design (src\Licensing\TrialUpdates.cs).
#   The registration setup (-Register) is always the Trial edition (2026-12-11: registration setup = Trial setup):
#       dist\DeepCarveSetup-Trial-Register.exe (was dist\DeepCarveSetup-Register.exe). It downloads trial releases only.
#   (-MlcFonts <folder> takes the MLC monument fonts from another folder; -NoFonts builds without them on
#   purpose. Without -NoFonts the build stops when no MLC fonts are found; see docs\Fonts.md)
param([string]$MlcFonts = '', [switch]$NoFonts, [switch]$Full, [switch]$Register, [ValidateSet('Full', 'Trial')][string]$Edition = 'Full')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root   = Split-Path $PSScriptRoot -Parent
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
$addonName = if ($Edition -eq 'Trial') { 'dist\DeepCarve-Trial' } else { 'dist\DeepCarve' }
$addon  = Join-Path $root $addonName
$editionArg = "-p:DeepCarveEdition=$Edition"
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
# the add-on build embeds. Without the key file the add-on is built with updates off. Never prints the key.
if ($Edition -eq 'Trial') { 'Update key: not used (the Trial edition carries no GitHub key)' } else { & (Join-Path $PSScriptRoot 'make-update-key.ps1') }
# 0c. the small setup's key (2026-12-10): tools\setup-key.txt -> src\DeepCarveSetup\obj\setup.key, a key of its own,
# because the small setup is a public file and its key can be taken out of it. Without tools\setup-key.txt it gets the
# add-on's key (said below: fine for a test, not for the website); without either it says it can't download.
$setupKey = if ($Edition -eq 'Trial') { 'Setup key: not used (the Trial edition carries no GitHub key)' } else { "$(& (Join-Path $PSScriptRoot 'make-update-key.ps1') -Setup)" }
$setupKey

# 1. the add-on (of this edition: -p:DeepCarveEdition), as it is in the source now, and DeepCarve Files (DeepCarveFiles.exe) beside it
# (a DeepCarve Files started from dist keeps DeepCarve.dll open, and the build could not replace it)
$open = Get-Process -Name 'DeepCarveFiles' -ErrorAction SilentlyContinue |
  Where-Object { -not $_.Path -or $_.Path.StartsWith($addon, [StringComparison]::OrdinalIgnoreCase) }
if ($open) { throw 'DeepCarve Files is running from dist\DeepCarve. Close it, then run this again.' }
# built from nothing each time: a file the add-on no longer has (removed 2026-12-06 and later) never goes into the setup.
# Only the build folder dist\DeepCarve is emptied; its full path is checked first.
if ((Test-Path -LiteralPath $addon) -and ([IO.Path]::GetFullPath($addon) -eq [IO.Path]::GetFullPath((Join-Path $root $addonName)))) {
  Remove-Item -LiteralPath $addon -Recurse -Force
}
& $dotnet build (Join-Path $root 'src\DeepCarveForCorel') -c Release -o $addon --nologo -v q $editionArg
if ($LASTEXITCODE -ne 0) { throw 'The add-on did not build.' }
& $dotnet build (Join-Path $root 'src\DeepCarveFiles') -c Release -o $addon --nologo -v q $editionArg
if ($LASTEXITCODE -ne 0) { throw 'DeepCarve Files did not build.' }
# the trial gate goes only into the Trial edition (DeepCarveForCorel.csproj); a Full add-on never carries it
$gateFiles = @('DeepCarveLicense.dll', 'DeepCarveLicenseHelper.exe') | Where-Object { Test-Path -LiteralPath (Join-Path $addon $_) }
if ($Edition -eq 'Trial' -and $gateFiles.Count -ne 2) { throw "The Trial add-on in $addonName lacks the trial gate (DeepCarveLicense.dll, DeepCarveLicenseHelper.exe)." }
if ($Edition -eq 'Full' -and $gateFiles.Count -gt 0) { throw "The Full add-on in $addonName carries trial files: $($gateFiles -join ', ')." }
"Add-on: the $Edition edition in $addonName"
# the Trial edition carries no GitHub key (2026-12-12): its programs are looked through for one (never printed)
function Assert-NoKey([string[]]$KeyArgs, [string]$What) {
  $o = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-no-key.ps1') @KeyArgs)
  $code = $LASTEXITCODE
  $o
  if ($code -ne 0) { throw "$What carries a download key. The Trial edition must carry none: do not hand it out." }
}
# and is pinned to its hosts (2026-12-12, tools\check-hosts.ps1): DeepCarve's own strings, attribute arguments and constants of each compiled program (not third-party DLLs or signatures)
function Assert-HostPin([string[]]$Files, [string]$What) {
  $o = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-hosts.ps1') -NoSource -Binaries ($Files -join '|'))
  $code = $LASTEXITCODE
  $o
  if ($code -ne 0) { throw "$What names a host outside the Trial edition's list. Do not hand it out." }
}
if ($Edition -eq 'Trial') {
  $pinned = @()
  foreach ($p in 'DeepCarve.dll', 'DeepCarveLicense.dll', 'DeepCarveLicenseHelper.exe', 'DeepCarveFiles.exe') {
    $pf = Join-Path $addon $p
    if (Test-Path -LiteralPath $pf) { Assert-NoKey @('-Exe', $pf) "$addonName\$p"; $pinned += $pf }
  }
  Assert-HostPin $pinned "The Trial add-on in $addonName"
}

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

# The names of the files built into a setup program. Looked up in a PowerShell of its own: the small and the full setup
# have the same name and version, and one process can look into only one of them.
function Get-SetupResources([string]$exe) {
  $env:DC_SETUP_LOOK = $exe
  try {
    $names = @(& powershell -NoProfile -Command '[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($env:DC_SETUP_LOOK)).GetManifestResourceNames()')
    if ($LASTEXITCODE -ne 0) { throw "Could not look into $exe." }
    return $names
  } finally { $env:DC_SETUP_LOOK = $null }
}
$out = Join-Path $root 'dist\setup-build'

if ($Full) {
  # 2. what the full setup carries: the add-on folder and the workspace script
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

  # 3. the full setup (built from nothing: the small and the full setup are two builds of one project)
  $fullExe = Join-Path $root $(if ($Edition -eq 'Trial') { 'dist\DeepCarveSetup-Trial-Full.exe' } else { 'dist\DeepCarveSetup-Full.exe' })
  & $dotnet build $setup -c Release -o $out --nologo -v q --no-incremental -p:FullSetup=true $editionArg
  if ($LASTEXITCODE -ne 0) { throw 'The full setup program did not build.' }
  Copy-Item (Join-Path $out 'DeepCarveSetup.exe') $fullExe -Force
  Remove-Item $out -Recurse -Force
  if ((Get-SetupResources $fullExe) -notcontains 'payload.zip') { throw "$fullExe holds no add-on files (payload.zip). Do not publish it." }
  "Made $fullExe with $($files.Count) add-on files ($([Math]::Round((Get-Item $fullExe).Length / 1MB, 1)) MB)"
  # the Trial setup: its own bytes and every file inside its payload.zip, looked through for a key
  if ($Edition -eq 'Trial') {
    Assert-NoKey @('-Exe', $fullExe) $fullExe
    Assert-NoKey @('-Zip', $zipFile) "A file inside $fullExe"
    Assert-HostPin @($fullExe) $fullExe
  }
}

# 4. the small setup for the website (the Full edition only): no add-on files inside; it signs in to DeepCarve, then
# downloads a release
if ($Edition -eq 'Full') {
$smallExe = Join-Path $root 'dist\DeepCarveSetup.exe'
& $dotnet build $setup -c Release -o $out --nologo -v q --no-incremental
if ($LASTEXITCODE -ne 0) { throw 'The setup program did not build.' }
Copy-Item (Join-Path $out 'DeepCarveSetup.exe') $smallExe -Force
Remove-Item $out -Recurse -Force
$inside = Get-SetupResources $smallExe
if ($inside -contains 'payload.zip') { throw "$smallExe carries add-on files (payload.zip). The small setup must not: nothing may be had from it without the sign-in." }
foreach ($lib in 'lib.Newtonsoft.Json.dll', 'lib.Microsoft.Web.WebView2.Core.dll', 'lib.Microsoft.Web.WebView2.WinForms.dll', 'lib.WebView2Loader.dll') {
  if ($inside -notcontains $lib) { throw "$smallExe lacks $lib, so its sign-in window could not open." }
}
"Made $smallExe, the small setup for the website ($([Math]::Round((Get-Item $smallExe).Length / 1MB, 1)) MB, no add-on files inside)"
if ($inside -notcontains 'DeepCarve.update.key') {
  Write-Warning 'The small setup was built without a key (tools\setup-key.txt or tools\update-key.txt), so it cannot download DeepCarve. Do not put this one on the website.'
} elseif ($setupKey -like '*its own key*') {
  'Small setup: download key embedded (its own key, tools\setup-key.txt)'
  'Before it goes on the website: check on GitHub that this key is for DeepCarveForCorel-Releases only, Contents: Read-only, nothing else (docs\Updates.md).'
} else {
  'Small setup: download key embedded'
  Write-Warning "This small setup carries the add-on's update key (there is no tools\setup-key.txt with a key of its own). Fine for a test on your own PC. Do not put this one on the website: anyone can take the key out of a public file, and revoking it would stop the updates of every installed add-on. Make a second read-only key first (docs\Updates.md, 'What to do to put it on the website')."
}
} else { 'No small sign-in setup for the Trial edition (its website file is the registration setup, -Register).' }

# 5. the registration setup (owner, 2026-12-11), always the Trial edition: the small setup with the registration marker inside. Checked like the
# small setup: no add-on files, the DLLs its animation needs (WebView2 and its loader), the marker.
if ($Register) {
  $regExe = Join-Path $root 'dist\DeepCarveSetup-Trial-Register.exe'
  # the registration setup's earlier name (before 2026-12-11): that build carried the download key. A leftover one next to
  # the key-free setup could be copied onto a convention laptop or USB stick by mistake, so it goes (review 2026-12-11).
  $oldRegExe = Join-Path $root 'dist\DeepCarveSetup-Register.exe'
  if (Test-Path -LiteralPath $oldRegExe) {
    Remove-Item -LiteralPath $oldRegExe -Force
    "Deleted the old $oldRegExe (the registration setup's earlier name; it carried the download key). Use $regExe."
  }
  & $dotnet build $setup -c Release -o $out --nologo -v q --no-incremental -p:RegisterSetup=true -p:DeepCarveEdition=Trial
  if ($LASTEXITCODE -ne 0) { throw 'The registration setup did not build.' }
  Copy-Item (Join-Path $out 'DeepCarveSetup.exe') $regExe -Force
  Remove-Item $out -Recurse -Force
  $regInside = Get-SetupResources $regExe
  if ($regInside -contains 'payload.zip') { throw "$regExe carries add-on files (payload.zip). The registration setup must not: nothing may be had from it without the registration." }
  foreach ($lib in 'lib.Newtonsoft.Json.dll', 'lib.Microsoft.Web.WebView2.Core.dll', 'lib.Microsoft.Web.WebView2.WinForms.dll', 'lib.WebView2Loader.dll') {
    if ($regInside -notcontains $lib) { throw "$regExe lacks $lib, so its window could not open." }
  }
  if ($regInside -notcontains 'DeepCarve.register') { throw "$regExe lacks its registration marker, so it would show the sign-in instead of the form." }
  "Made $regExe, the registration setup ($([Math]::Round((Get-Item $regExe).Length / 1MB, 1)) MB, no add-on files inside, the WebView2 loader inside)"
  # no download key inside (2026-12-11): its only download is deepcarve.design's link. The resource, and each key of
  # tools\update-key.txt and tools\setup-key.txt in every form a build could hold it, looked for in the file's bytes.
  if ($regInside -contains 'DeepCarve.update.key') { throw "$regExe carries a download key (the resource DeepCarve.update.key). The registration setup must not." }
  $noKey = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-no-key.ps1') -Exe $regExe)
  if ($LASTEXITCODE -ne 0) { $noKey; throw "$regExe carries a download key. Do not hand it out." }
  $noKey
  # pinned to the Trial edition's hosts (2026-12-12): download.deepcarve.design, nothing of HubSpot or GitHub itself
  $pin = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-hosts.ps1') -NoSource -Binaries $regExe)
  if ($LASTEXITCODE -ne 0) { $pin; throw "$regExe names a host outside the Trial edition's list. Do not hand it out." }
  $pin
}
