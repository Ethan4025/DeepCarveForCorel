# Publishes a DeepCarve release to the private releases repo, where the add-on's update check finds it
# (owner, 2026-12-09: "every time Corel opens it checks the repo to see if it needs to update").
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -Notes "What changed"
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -WhatIf      (changes nothing)
#
# Steps: 1. bump the version 0.1.N -> 0.1.N+1 in src\Directory.Build.props (-Bump none keeps it)
#        2. stop when tools\update-key.txt is missing (a setup without a key could never update itself), unless -AllowNoKey
#        3. tools\check-build.ps1 -Name release must print its 7 OK lines
#        4. tools\make-setup.ps1 -Full (-NoFonts passed on) builds dist\DeepCarveSetup-Full.exe, the setup that carries the
#           add-on files, with the key embedded; it is copied to dist\release\DeepCarveSetup.exe (the name every installed
#           add-on asks for). The small setup for the website (dist\DeepCarveSetup.exe, 2026-12-10) is built too, but is
#           never published here: a release must hold the add-on files, or no add-on could update and the small setup
#           would have nothing to download.
#        5. dist\release.json: { version, channel, file, sha256, size, date, notes }
#        6. gh release create v<version> with both files in Ethan4025/DeepCarveForCorel-Releases
# During the beta every release is a test release (--prerelease, channel "beta"). After the beta, -Channel stable makes a
# full release, which the owner approves each time (-Approved says the owner has).
# The version change is put back when a later step fails. The key is never printed.
param(
  [ValidateSet('patch', 'none')][string]$Bump = 'patch',
  [string]$Notes = '',
  [switch]$NoFonts,
  [switch]$AllowNoKey,
  [ValidateSet('beta', 'stable')][string]$Channel = 'beta',
  [switch]$Approved,
  [switch]$WhatIf
)
$ErrorActionPreference = 'Stop'
$root  = Split-Path $PSScriptRoot -Parent
$props = Join-Path $root 'src\Directory.Build.props'
$repo  = 'Ethan4025/DeepCarveForCorel-Releases'
$gh    = 'C:\Program Files\GitHub CLI\gh.exe'
$full  = Join-Path $root 'dist\DeepCarveSetup-Full.exe'
$exe   = Join-Path $root 'dist\release\DeepCarveSetup.exe'
$json  = Join-Path $root 'dist\release.json'
$keyFile = Join-Path $PSScriptRoot 'update-key.txt'

# 1. the version
$propsText = [IO.File]::ReadAllText($props)
$m = [regex]::Match($propsText, '<Version>(\d+)\.(\d+)\.(\d+)</Version>')
if (-not $m.Success) { throw 'No <Version>a.b.c</Version> in src\Directory.Build.props.' }
$old = '{0}.{1}.{2}' -f $m.Groups[1].Value, $m.Groups[2].Value, $m.Groups[3].Value
$ver = if ($Bump -eq 'patch') { '{0}.{1}.{2}' -f $m.Groups[1].Value, $m.Groups[2].Value, ([int]$m.Groups[3].Value + 1) } else { $old }
$tag = 'v' + $ver
$title = if ($Channel -eq 'beta') { "DeepCarve $ver (beta)" } else { "DeepCarve $ver" }
if (-not $Notes) { $Notes = $title }
if ($Channel -eq 'stable' -and -not $Approved -and -not $WhatIf) { throw 'A stable release needs the owner''s approval: add -Approved once the owner has approved this release.' }

# The notes go to gh in a file: Windows PowerShell 5.1 does not escape a " inside an argument to a program, so
# -Notes 'Fixed the "Proof" button' would reach gh split into several arguments (owner, 2026-12-09).
$notesFile = Join-Path $root 'dist\release-notes.txt'
$ghArgs = @('release', 'create', $tag, $exe, $json, '--repo', $repo, '--title', $title, '--notes-file', $notesFile)
if ($Channel -eq 'beta') { $ghArgs += '--prerelease' }
$makeArgs = @('-Full'); if ($NoFonts) { $makeArgs += '-NoFonts' }

function Get-ReleaseJson([string]$file) {
  $o = [ordered]@{ version = $ver; channel = $Channel; file = 'DeepCarveSetup.exe' }
  if (Test-Path -LiteralPath $file) {
    $o.sha256 = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $o.size = (Get-Item -LiteralPath $file).Length
  } else { $o.sha256 = '(not built)'; $o.size = '(not built)' }
  $o.date = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
  $o.notes = $Notes
  return ($o | ConvertTo-Json)
}

if ($WhatIf) {
  'What if (nothing is changed, built or published):'
  "  version: $old -> $ver" + $(if ($Bump -eq 'none') { ' (not bumped)' } else { '' })
  "  channel: $Channel" + $(if ($Channel -eq 'beta') { ' (a test release, --prerelease)' } else { ' (a full release; needs -Approved)' })
  '  update key: ' + $(if (Test-Path -LiteralPath $keyFile) { 'tools\update-key.txt found' } elseif ($AllowNoKey) { 'not found (-AllowNoKey: the setup will have updates off)' } else { 'not found: the real run would stop here' })
  "  1. set <Version>$ver</Version> in src\Directory.Build.props"
  '  2. powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-build.ps1 -Name release   (must print 7 OK lines)'
  '  3. powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1 ' + ($makeArgs -join ' ')
  '     and copy dist\DeepCarveSetup-Full.exe (the setup with the add-on files) to dist\release\DeepCarveSetup.exe'
  "  4. check that $tag is not already in $repo (gh release view)"
  '  5. write dist\release.json:'
  (Get-ReleaseJson $exe) -split "`r?`n" | ForEach-Object { '       ' + $_ }
  if (Test-Path -LiteralPath $exe) { '     (sha256 and size above are of the dist\release\DeepCarveSetup.exe there now; the real run rebuilds it first)' }
  '     and dist\release-notes.txt: ' + $Notes
  '  6. & "' + $gh + '" ' + (($ghArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' ')
  return
}

# 2. the key
if (-not (Test-Path -LiteralPath $keyFile) -and -not $AllowNoKey) {
  throw 'tools\update-key.txt is missing, so this setup could never update itself. Save the read-only key there (docs\Updates.md), or add -AllowNoKey.'
}
if (-not (Test-Path -LiteralPath $gh)) { throw "GitHub CLI not found at $gh." }

$bumped = $false
try {
  if ($ver -ne $old) {
    [IO.File]::WriteAllText($props, $propsText.Replace($m.Value, "<Version>$ver</Version>"))
    $bumped = $true
    "Version: $old -> $ver"
  }

  # 3. the build check (stderr of the child must not stop this script: Windows PowerShell turns it into errors)
  $ErrorActionPreference = 'Continue'
  $check = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-build.ps1') -Name release 2>&1 | ForEach-Object { "$_" }
  $check
  $ok = @($check | Where-Object { $_ -match '\bOK$' }).Count
  if ($ok -ne 7) { throw "The build check printed $ok OK lines, not 7. Nothing was published." }

  # 4. the setup (embeds the key through make-update-key.ps1)
  & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'make-setup.ps1') @makeArgs
  if ($LASTEXITCODE) { throw 'make-setup.ps1 failed. Nothing was published.' }
  if (-not (Test-Path -LiteralPath $full)) { throw 'dist\DeepCarveSetup-Full.exe was not made. Nothing was published.' }
  $ErrorActionPreference = 'Stop'
  # 4b. the release's DeepCarveSetup.exe is the full setup. Checked: a setup without the add-on files inside (the small
  # one for the website) must never be published, since every installed add-on installs what the release holds.
  New-Item -ItemType Directory -Force (Split-Path $exe -Parent) | Out-Null
  Copy-Item -LiteralPath $full -Destination $exe -Force
  $inside = @([Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($exe)).GetManifestResourceNames())
  if ($inside -notcontains 'payload.zip') { throw 'dist\release\DeepCarveSetup.exe holds no add-on files (payload.zip). Nothing was published.' }

  # 5. release.json and the notes file
  [IO.File]::WriteAllText($json, (Get-ReleaseJson $exe), (New-Object Text.UTF8Encoding $false))
  [IO.File]::WriteAllText($notesFile, $Notes, (New-Object Text.UTF8Encoding $false))
  "Wrote $json"

  # 6. the release (a tag left by an earlier, half-finished run is not overwritten)
  $ErrorActionPreference = 'Continue'
  & $gh release view $tag --repo $repo *> $null
  $exists = ($LASTEXITCODE -eq 0)
  $ErrorActionPreference = 'Stop'
  if ($exists) {
    throw "$tag is already in $repo (perhaps from a run that stopped half way). Check it on GitHub; if it is not a finished release, delete it with: & `"$gh`" release delete $tag --repo $repo --cleanup-tag --yes  then run this again. Nothing was published."
  }
  & $gh @ghArgs
  if ($LASTEXITCODE) {
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Continue'
    & $gh release view $tag --repo $repo *> $null
    $half = ($LASTEXITCODE -eq 0)
    $ErrorActionPreference = 'Stop'
    if ($half) {
      throw "gh release create failed (exit $code) after it made $tag, so a half-finished release is in $repo. The add-on skips it (it needs both files). Delete it with: & `"$gh`" release delete $tag --repo $repo --cleanup-tag --yes  then run this again."
    }
    throw "gh release create failed (exit $code). Nothing was published."
  }
  $bumped = $false
  "Published $title to $repo"
}
finally {
  if ($bumped) { [IO.File]::WriteAllText($props, $propsText); "Version put back to $old" }
}
