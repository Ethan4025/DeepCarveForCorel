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
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoFonts -Bump none -DryRun
#
# -DryRun (2026-12-10) does steps 1 to 5 for real (the version, the key check, the build check, both setups) but never
# talks to GitHub: DeepCarveSetup.exe, release.json and release-notes.txt go to dist\release-preview, it prints what it
# would publish (tag, channel, files, sizes, SHA-256) and the version is always put back. tools\test-small-setup.ps1
# then installs that preview through the small setup's own code, from a local test server.
# -NoFonts: the release carries no MLC fonts (owner, 2026-12-10: left out of what the website setup downloads). Checked:
# the payload then holds nothing under DeepCarve/Fonts/MLC.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoFonts -FromPreview
#
# -FromPreview (2026-12-10, after review): publishes the very files the dry run made and tools\test-small-setup.ps1
# installed, nothing rebuilt (a rebuild never gives the same bytes twice). It stops unless dist\release-preview\tested.json
# (written by the test only on "E2E OK") has the SHA-256 of DeepCarveSetup.exe, release.json, release-notes.txt and the
# small setup dist\DeepCarveSetup.exe as they are now, the commit checked out is the one tested (with no uncommitted
# changes), release.json is the version in src\Directory.Build.props and the channel asked for, and the add-on inside is
# that version, carries the update key and, with -NoFonts, no MLC font (tools\release-preview.ps1). The version is never
# changed (-Bump patch is refused): bump it in a commit first, then dry run, test, publish with -FromPreview. The notes are
# the dry run's (release-notes.txt); a different -Notes is refused.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -Edition Both -NoFonts -Bump none -DryRun
#
# -Edition (2026-12-11, docs\Trial-Merge.md): Full (the default: tag v<version>, DeepCarveSetup.exe, release.json, as
# before) or Trial (tag trial-v<version>, DeepCarveSetup-Trial.exe, release-trial.json, in the same releases repo; built
# with tools\make-setup.ps1 -Edition Trial -Full from the same commit). Both = Full, then Trial, for -WhatIf / -DryRun only.
# A Full add-on never takes a trial release and a Trial add-on takes only trial releases (Policy\ReleaseNames.cs). Trial
# releases are not published yet: -DryRun and -WhatIf only until the website's calls are tried and the owner says so (the trial public key is built in since 2026-12-11).
param(
  [ValidateSet('Full', 'Trial', 'Both')][string]$Edition = 'Full',
  [ValidateSet('patch', 'none')][string]$Bump = 'patch',
  [string]$Notes = '',
  [switch]$NoFonts,
  [switch]$AllowNoKey,
  [ValidateSet('beta', 'stable')][string]$Channel = 'beta',
  [switch]$Approved,
  [switch]$WhatIf,
  [switch]$DryRun,
  [switch]$FromPreview
)
# -Edition Both: the Full and the Trial edition of the same commit and version, one after the other (dry run / what if
# only; nothing is ever published for both at once).
if ($Edition -eq 'Both') {
  if ($FromPreview -or -not ($WhatIf -or $DryRun)) { throw '-Edition Both is for -WhatIf and -DryRun only. Publish each edition on its own.' }
  if ($Bump -ne 'none' -and -not $WhatIf) { throw '-Edition Both builds both editions of one version: bump the version in a commit first, then use -Bump none.' }
  foreach ($ed in 'Full', 'Trial') {
    "==== the $ed edition"
    $p = @{} + $PSBoundParameters
    $p['Edition'] = $ed
    & $PSCommandPath @p
  }
  return
}
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root  = Split-Path $PSScriptRoot -Parent
$props = Join-Path $root 'src\Directory.Build.props'
$repo  = 'Ethan4025/DeepCarveForCorel-Releases'
$gh    = 'C:\Program Files\GitHub CLI\gh.exe'
$isTrial = ($Edition -eq 'Trial')
# the release names of this edition (src\DeepCarveForCorel\Policy\ReleaseNames.cs: the add-on takes only its own)
$tagPrefix = if ($isTrial) { 'trial-v' } else { 'v' }
$setupName = if ($isTrial) { 'DeepCarveSetup-Trial.exe' } else { 'DeepCarveSetup.exe' }
$infoName = if ($isTrial) { 'release-trial.json' } else { 'release.json' }
$full  = Join-Path $root $(if ($isTrial) { 'dist\DeepCarveSetup-Trial-Full.exe' } else { 'dist\DeepCarveSetup-Full.exe' })
$preview = Join-Path $root $(if ($isTrial) { 'dist\release-preview-trial' } else { 'dist\release-preview' })
$small = Join-Path $root 'dist\DeepCarveSetup.exe'
$inPreview = $DryRun -or $FromPreview
$outDir = if ($inPreview) { $preview } else { Join-Path $root $(if ($isTrial) { 'dist\release-trial' } else { 'dist\release' }) }
$exe   = Join-Path $outDir $setupName
$json  = if ($inPreview) { Join-Path $preview $infoName } else { Join-Path $root ('dist\' + $infoName) }
$payloadZip = Join-Path $root 'src\DeepCarveSetup\payload.zip'
$keyFile = Join-Path $PSScriptRoot 'update-key.txt'
. (Join-Path $PSScriptRoot 'release-preview.ps1')
# Trial releases are built and dry-run here, never published yet: the website's trial calls (tried against the deployed site) and the
# owner's OK come first (docs\Trial-Merge.md).
# The trial public key (src\Licensing\TrialPublicKey.cs, from `npm run key:public` in the website folder; built in since
# 2026-12-11): a build with it emptied would have the trial gate off and check no signed answer from deepcarve.design. This stays
# when the line after it is lifted: a Trial release without the key is never published.
$trialKeyBuilt = $false
if ($isTrial) {
  $tpk = [IO.File]::ReadAllText((Join-Path $root 'src\Licensing\TrialPublicKey.cs'))
  $trialKeyBuilt = ($tpk -match 'BuiltModulus = "[A-Za-z0-9+/]{340,}={0,2}"') -and ($tpk -match 'BuiltExponent = "[A-Za-z0-9+/]+={0,2}"')
}
if ($isTrial -and -not $trialKeyBuilt -and ($FromPreview -or -not ($WhatIf -or $DryRun))) { throw 'The trial public key is not built in (src\Licensing\TrialPublicKey.cs is empty): paste the modulus and exponent from `npm run key:public` in the website folder, then build again. Nothing was published.' }
if ($isTrial -and ($FromPreview -or -not ($WhatIf -or $DryRun))) { throw 'Trial releases are not published yet (docs\Trial-Merge.md): use -DryRun or -WhatIf, without -FromPreview.' }
if ($FromPreview -and $DryRun) { throw '-FromPreview publishes the preview a dry run made; it cannot be a dry run itself.' }
if ($FromPreview -and $PSBoundParameters.ContainsKey('Bump') -and $Bump -ne 'none') { throw '-FromPreview never changes the version: the preview was built with the version in src\Directory.Build.props. Leave out -Bump.' }

# 1. the version
$propsText = [IO.File]::ReadAllText($props)
$m = [regex]::Match($propsText, '<Version>(\d+)\.(\d+)\.(\d+)</Version>')
if (-not $m.Success) { throw 'No <Version>a.b.c</Version> in src\Directory.Build.props.' }
$old = '{0}.{1}.{2}' -f $m.Groups[1].Value, $m.Groups[2].Value, $m.Groups[3].Value
$ver = if ($Bump -eq 'patch' -and -not $FromPreview) { '{0}.{1}.{2}' -f $m.Groups[1].Value, $m.Groups[2].Value, ([int]$m.Groups[3].Value + 1) } else { $old }
$tag = $tagPrefix + $ver
$name = if ($isTrial) { 'DeepCarve Trial' } else { 'DeepCarve' }
$title = if ($Channel -eq 'beta') { "$name $ver (beta)" } else { "$name $ver" }
$notesFile = if ($inPreview) { Join-Path $preview 'release-notes.txt' } else { Join-Path $root $(if ($isTrial) { 'dist\release-notes-trial.txt' } else { 'dist\release-notes.txt' }) }
if ($FromPreview -and (Test-Path -LiteralPath $notesFile)) {
  # the notes are the dry run's: release.json carries them too, and the test stamped both files
  $previewNotes = [IO.File]::ReadAllText($notesFile).TrimStart([char]0xFEFF)
  if ($Notes -and $Notes -ne $previewNotes) { throw "-Notes differs from the dry run's notes ('$previewNotes'). Leave -Notes out, or run the dry run and the test again with the new notes." }
  $Notes = $previewNotes
}
if (-not $Notes) { $Notes = $title }
if ($Channel -eq 'stable' -and -not $Approved -and -not $WhatIf -and -not $DryRun) { throw 'A stable release needs the owner''s approval: add -Approved once the owner has approved this release.' }

# The notes go to gh in a file: Windows PowerShell 5.1 does not escape a " inside an argument to a program, so
# -Notes 'Fixed the "Proof" button' would reach gh split into several arguments (owner, 2026-12-09).
$ghArgs = @('release', 'create', $tag, $exe, $json, '--repo', $repo, '--title', $title, '--notes-file', $notesFile)
if ($Channel -eq 'beta') { $ghArgs += '--prerelease' }
$makeArgs = @('-Full', '-Edition', $Edition); if ($NoFonts) { $makeArgs += '-NoFonts' }

function Get-ReleaseJson([string]$file) {
  $o = [ordered]@{ version = $ver; channel = $Channel; file = $setupName }
  if (Test-Path -LiteralPath $file) {
    $o.sha256 = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $o.size = (Get-Item -LiteralPath $file).Length
  } else { $o.sha256 = '(not built)'; $o.size = '(not built)' }
  $o.date = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
  $o.notes = $Notes
  return ($o | ConvertTo-Json)
}

function Get-GhLine { '& "' + $gh + '" ' + (($ghArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' ') }

# -FromPreview: the checks before anything goes to GitHub (also with -WhatIf, which then only reports them)
function Show-PreviewGate($gate) {
  "From the tested preview ($preview), nothing rebuilt:"
  foreach ($l in $gate.Seen) { '  ' + $l }
  foreach ($p in $gate.Problems) { '  STOP  ' + $p }
}

if ($WhatIf -and $FromPreview) {
  'What if (nothing is changed, built or published):'
  "  version: $ver (src\Directory.Build.props; -FromPreview never changes it)   channel: $Channel"
  $gate = Test-DcPreview -Preview $preview -Small $small -Root $root -Version $ver -Channel $Channel -NoFonts:$NoFonts -AllowNoKey:$AllowNoKey
  Show-PreviewGate $gate
  if ($gate.Problems.Count) { '  The real run would stop here: nothing would be published.' } else { '  All checks pass. The real run would check that ' + $tag + ' is not in ' + $repo + ', then: ' + (Get-GhLine) }
  "  notes: $Notes"
  return
}

if ($WhatIf) {
  'What if (nothing is changed, built or published):'
  "  version: $old -> $ver" + $(if ($Bump -eq 'none') { ' (not bumped)' } else { '' })
  "  channel: $Channel" + $(if ($Channel -eq 'beta') { ' (a test release, --prerelease)' } else { ' (a full release; needs -Approved)' })
  '  update key: ' + $(if (Test-Path -LiteralPath $keyFile) { 'tools\update-key.txt found' } elseif ($AllowNoKey) { 'not found (-AllowNoKey: the setup will have updates off)' } else { 'not found: the real run would stop here' })
  if ($isTrial) { '  trial public key: ' + $(if ($trialKeyBuilt) { 'built in (src\Licensing\TrialPublicKey.cs)' } else { 'NOT built in: a real Trial release would stop here (npm run key:public in the website folder)' }) }
  "  1. set <Version>$ver</Version> in src\Directory.Build.props"
  '  edition: ' + $Edition + '   tag ' + $tag + ', files ' + $setupName + ' and ' + $infoName
  '  2. powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-build.ps1 -Name release   (must print all its OK lines)'
  '  3. powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-setup.ps1 ' + ($makeArgs -join ' ')
  '     and copy ' + $full.Substring($root.Length + 1) + ' (the setup with the add-on files) to ' + $exe.Substring($root.Length + 1)
  "  4. check that $tag is not already in $repo (gh release view)"
  '  5. write ' + $json.Substring($root.Length + 1) + ':'
  (Get-ReleaseJson $exe) -split "`r?`n" | ForEach-Object { '       ' + $_ }
  if (Test-Path -LiteralPath $exe) { '     (sha256 and size above are of the ' + $exe.Substring($root.Length + 1) + ' there now; the real run rebuilds it first)' }
  '     and ' + $notesFile.Substring($root.Length + 1) + ': ' + $Notes
  if ($isTrial) { '  6. (not for a Trial release yet: -DryRun only; it would be:)' }
  '  6. & "' + $gh + '" ' + (($ghArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' ')
  return
}

# 2. the key (-FromPreview: the add-on inside the tested setup is checked for it instead)
if (-not $FromPreview -and -not (Test-Path -LiteralPath $keyFile) -and -not $AllowNoKey) {
  throw 'tools\update-key.txt is missing, so this setup could never update itself. Save the read-only key there (docs\Updates.md), or add -AllowNoKey.'
}
if (-not $DryRun -and -not (Test-Path -LiteralPath $gh)) { throw "GitHub CLI not found at $gh." }

$bumped = $false
try {
 if ($FromPreview) {
  # 2-5 were done by the dry run and checked by the end-to-end test: publish those bytes, or nothing
  $gate = Test-DcPreview -Preview $preview -Small $small -Root $root -Version $ver -Channel $Channel -NoFonts:$NoFonts -AllowNoKey:$AllowNoKey
  Show-PreviewGate $gate
  if ($gate.Problems.Count) { throw "$($gate.Problems.Count) check(s) above failed. Nothing was published." }
 } else {
  # a new preview: the stamp of the last one no longer applies
  if ($DryRun) { Remove-Item -LiteralPath (Join-Path $preview 'tested.json') -Force -ErrorAction SilentlyContinue }
  if ($ver -ne $old) {
    [IO.File]::WriteAllText($props, $propsText.Replace($m.Value, "<Version>$ver</Version>"))
    $bumped = $true
    "Version: $old -> $ver"
  }

  # 3. the build check (stderr of the child must not stop this script: Windows PowerShell turns it into errors)
  $ErrorActionPreference = 'Continue'
  $check = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-build.ps1') -Name release 2>&1 | ForEach-Object { "$_" }
  $check
  # every line of the check must be one of its OK lines (or the gate's note); all of them must be there
  $need = @('check build OK', 'DeepCarve Files and Setup build OK', 'self-tests OK', 'window page OK', 'shape builder ids OK', '3D Proof page OK',
    'workspace script OK', 'license build OK', 'license self-test OK', 'trial add-on build OK', 'trial policy, update and setup self-tests OK', 'edition source check OK', 'installer trial flow OK')
  $other = @($check | Where-Object { $_ -and $need -notcontains $_ -and $_ -notlike 'license gate:*' })
  $missing = @($need | Where-Object { $check -notcontains $_ })
  if ($other.Count -or $missing.Count) { throw "The build check did not pass (missing: $($missing -join ', '); not an OK line: $($other -join ' | ')). Nothing was published." }

  # 4. the setup (embeds the key through make-update-key.ps1)
  & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'make-setup.ps1') @makeArgs
  if ($LASTEXITCODE) { throw 'make-setup.ps1 failed. Nothing was published.' }
  if (-not (Test-Path -LiteralPath $full)) { throw ($full.Substring($root.Length + 1) + ' was not made. Nothing was published.') }
  $ErrorActionPreference = 'Stop'
  # 4b. the release's DeepCarveSetup.exe is the full setup. Checked: a setup without the add-on files inside (the small
  # one for the website) must never be published, since every installed add-on installs what the release holds.
  New-Item -ItemType Directory -Force (Split-Path $exe -Parent) | Out-Null
  Copy-Item -LiteralPath $full -Destination $exe -Force
  $inside = @([Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($exe)).GetManifestResourceNames())
  if ($inside -notcontains 'payload.zip') { throw ($exe.Substring($root.Length + 1) + ' holds no add-on files (payload.zip). Nothing was published.') }
  # 4c. the add-on inside carries this version (installed copies and the small setup compare it with release.json), and
  # with -NoFonts no MLC font
  $dll = Join-Path $root $(if ($isTrial) { 'dist\DeepCarve-Trial\DeepCarve.dll' } else { 'dist\DeepCarve\DeepCarve.dll' })
  $dllVer = "$((Get-Item -LiteralPath $dll).VersionInfo.ProductVersion)" -replace '[+-].*$', ''
  if ($dllVer -ne $ver) { throw "The add-on in the setup is version '$dllVer', not $ver. Nothing was published." }
  $zip = [IO.Compression.ZipFile]::OpenRead($payloadZip)
  try {
    $mlc = @($zip.Entries | Where-Object { $_.FullName -like 'DeepCarve/Fonts/MLC/*' -and $_.Name }).Count
    $addonFiles = @($zip.Entries | Where-Object { $_.FullName -like 'DeepCarve/*' -and $_.Name }).Count
    $gate = @($zip.Entries | Where-Object { $_.FullName -eq 'DeepCarve/DeepCarveLicense.dll' }).Count
  } finally { $zip.Dispose() }
  # the edition inside: the trial gate only in a Trial release, never in a Full one
  if ($isTrial -and -not $gate) { throw 'The Trial setup carries no trial gate (DeepCarveLicense.dll). Nothing was published.' }
  if (-not $isTrial -and $gate) { throw 'The Full setup carries the trial gate (DeepCarveLicense.dll). Nothing was published.' }
  if ($NoFonts -and $mlc -gt 0) { throw "-NoFonts, but the setup carries $mlc files in DeepCarve/Fonts/MLC. Nothing was published." }
  "Add-on in the setup: the $Edition edition, version $dllVer, $addonFiles files, " + $(if ($mlc) { "$mlc MLC font files" } else { 'no MLC fonts' })

  # 5. release.json and the notes file
  [IO.File]::WriteAllText($json, (Get-ReleaseJson $exe), (New-Object Text.UTF8Encoding $false))
  [IO.File]::WriteAllText($notesFile, $Notes, (New-Object Text.UTF8Encoding $false))
  "Wrote $json"
 }

  if ($DryRun) {
    # nothing goes to GitHub; the version change (if any) is put back below
    $info = [IO.File]::ReadAllText($json) | ConvertFrom-Json
    ''
    'Dry run: nothing was published. It would publish:'
    "  repo:    $repo"
    "  tag:     $tag   title: $title"
    "  channel: $Channel" + $(if ($Channel -eq 'beta') { ' (a test release, --prerelease)' } else { ' (a full release)' })
    "  files (in $outDir):"
    foreach ($f in @($exe, $json)) {
      $fi = Get-Item -LiteralPath $f
      '    {0,-20} {1,12:N0} bytes  sha256 {2}' -f $fi.Name, $fi.Length, (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    "  release.json: version $($info.version), channel $($info.channel), file $($info.file), size $($info.size), sha256 $($info.sha256)"
    "  notes:   $Notes"
    if ($isTrial) {
      "  a trial release would be tagged $tag with $setupName and $infoName (the Full edition's add-ons never take it)"
      '  Trial releases are not published yet (docs\Trial-Merge.md). The registration setup for the website: tools\make-setup.ps1 -NoFonts -Register'
      if ($ver -ne $old) { "  (the version is put back to $old now)" }
      return
    }
    if (Test-Path -LiteralPath $small) {
      $si = Get-Item -LiteralPath $small
      '  not published (the website file): dist\DeepCarveSetup.exe {0:N0} bytes  sha256 {1}' -f $si.Length, (Get-FileHash -LiteralPath $small -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    '  the real run (-FromPreview) would then: ' + (Get-GhLine)
    '  Next: powershell -NoProfile -ExecutionPolicy Bypass -File tools\test-small-setup.ps1   (installs this preview through the small setup''s code, locally; on "E2E OK" it stamps these files in tested.json)'
    '  Then: powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 ' + $(if ($NoFonts) { '-NoFonts ' } else { '' }) + $(if ($Channel -ne 'beta') { "-Channel $Channel -Approved " } else { '' }) + '-FromPreview   (publishes exactly these files, or nothing)'
    if ($ver -ne $old) { "  (the version is put back to $old now: for -FromPreview, commit <Version>$ver</Version> first, then dry run and test again with -Bump none)" }
    return
  }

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
  if ($FromPreview) { 'The small setup for the website (not published here) is the one the test checked: dist\DeepCarveSetup.exe sha256 ' + (Get-DcSha256 $small) }
}
finally {
  if ($bumped) { [IO.File]::WriteAllText($props, $propsText); "Version put back to $old" }
}
