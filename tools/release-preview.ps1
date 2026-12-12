# The release preview and its test stamp (2026-12-10, after review: "the release that gets published is not the file the
# end-to-end test checked"). Used by tools\publish-release.ps1 and tools\test-small-setup.ps1 (dot-sourced), and run on
# its own with -Inspect to look inside one setup in a fresh process (an assembly is loaded only once per process).
#
#   publish-release.ps1 -DryRun     builds dist\release-preview\ (DeepCarveSetup.exe, release.json, release-notes.txt)
#                                   and the small setup dist\DeepCarveSetup.exe
#   test-small-setup.ps1            installs that preview through the small setup's code; only on "E2E OK" it writes
#                                   dist\release-preview\tested.json: the SHA-256 of those four files, the version, the
#                                   git commit and whether the source had uncommitted changes
#   publish-release.ps1 -FromPreview publishes exactly those files, nothing rebuilt, and stops unless every file still has
#                                   the SHA-256 the test stamped, the commit is the one checked out, and the setup inside
#                                   holds the add-on of that version (with -NoFonts: no MLC font, and the update key)
#
# The Trial edition (2026-12-11): publish-release.ps1 -Edition Trial -DryRun builds dist\release-preview-trial\
# (DeepCarveSetup-Trial.exe, DeepCarveRegister.exe = the registration setup, release-trial.json, release-notes.txt) and
# stamps it in dryrun.json (no end-to-end install test exists for the Trial edition: the stamp is the dry run's own, made
# only after all its checks passed). -Edition Trial -FromPreview publishes exactly those files (Test-DcTrialPreview).
#
# The Trial edition carries NO GitHub key (owner, 2026-12-12): its setup and every file in its payload.zip must pass
# tools\check-no-key.ps1 (Test-DcTrialSetupKeys), and the add-on inside must have no key resource ("no update key").
#
# Nothing here prints a key: only whether a resource of that name is there.
param([string]$Inspect = '', [string]$InspectRegister = '', [string]$ExtractPayload = '', [string]$To = '')

if ($ExtractPayload) {
  # the payload.zip a setup carries, written to -To (in a process of its own: an assembly is loaded once per process)
  $ErrorActionPreference = 'Stop'
  $a = [Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($ExtractPayload))
  $s = $a.GetManifestResourceStream('payload.zip')
  if (-not $s) { 'payload=False'; exit 0 }
  $fs = [IO.File]::Create($To)
  try { $s.CopyTo($fs) } finally { $fs.Dispose(); $s.Dispose() }
  'payload=True'
  exit 0
}

if ($InspectRegister) {
  # the registration setup, looked into without starting it: its marker, no add-on files, no download key resource, its
  # version, the Trial setup's own types (the phone check and trial start) and whether the trial public key is built in
  $ErrorActionPreference = 'Stop'
  $a = [Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($InspectRegister))
  $names = @($a.GetManifestResourceNames())
  'register=' + ($names -contains 'DeepCarve.register')
  'payload=' + ($names -contains 'payload.zip')
  'updatekey=' + ($names -contains 'DeepCarve.update.key')
  'version=' + $a.GetName().Version.ToString(3)
  $trialTypes = 0
  foreach ($t in 'DeepCarve.Setup.TrialFolderAccess', 'DeepCarve.Licensing.TrialStartClient') {
    try { if ($a.GetType($t, $false)) { $trialTypes++ } } catch { }
  }
  'trial=' + ($trialTypes -eq 2)
  $mod = ''
  try { $mod = "$($a.GetType('DeepCarve.Licensing.TrialPublicKey', $true).GetField('BuiltModulus', [Reflection.BindingFlags]'Public,NonPublic,Static').GetRawConstantValue())" } catch { }
  'trialkey=' + ($mod.Length -ge 340)
  exit 0
}

if ($Inspect) {
  # one setup, looked into without starting it: payload, the add-on's version, MLC fonts, the add-on's update key
  $ErrorActionPreference = 'Stop'
  Add-Type -AssemblyName System.IO.Compression
  $a = [Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($Inspect))
  $names = @($a.GetManifestResourceNames())
  'payload=' + ($names -contains 'payload.zip')
  if ($names -contains 'payload.zip') {
    $ms = New-Object IO.MemoryStream
    $a.GetManifestResourceStream('payload.zip').CopyTo($ms)
    $ms.Position = 0
    $zip = New-Object IO.Compression.ZipArchive($ms, [IO.Compression.ZipArchiveMode]::Read)
    try {
      'files=' + @($zip.Entries | Where-Object { $_.FullName -like 'DeepCarve/*' -and $_.Name }).Count
      'mlc=' + @($zip.Entries | Where-Object { $_.FullName -like 'DeepCarve/Fonts/MLC/*' -and $_.Name }).Count
      'gate=' + [bool]$zip.GetEntry('DeepCarve/DeepCarveLicense.dll')
      $dll = $zip.GetEntry('DeepCarve/DeepCarve.dll')
      if ($dll) {
        $ds = New-Object IO.MemoryStream
        $s = $dll.Open(); try { $s.CopyTo($ds) } finally { $s.Dispose() }
        $d = [Reflection.Assembly]::ReflectionOnlyLoad($ds.ToArray())
        'addon=' + $d.GetName().Version.ToString(3)
        'key=' + (@($d.GetManifestResourceNames()) -contains 'DeepCarve.update.key')
      } else { 'addon=(no DeepCarve/DeepCarve.dll)'; 'key=False' }
      $lic = $zip.GetEntry('DeepCarve/DeepCarveLicense.dll')
      if ($lic) {
        $ls = New-Object IO.MemoryStream
        $s = $lic.Open(); try { $s.CopyTo($ls) } finally { $s.Dispose() }
        'licensekey=' + (@([Reflection.Assembly]::ReflectionOnlyLoad($ls.ToArray()).GetManifestResourceNames()) -contains 'DeepCarve.update.key')
      } else { 'licensekey=False' }
    } finally { $zip.Dispose() }
  }
  exit 0
}

function Get-DcSha256([string]$file) {
  if (-not (Test-Path -LiteralPath $file)) { return $null }
  return (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
}

# the files a release preview is made of, by the name the stamp gives them
function Get-DcPreviewFiles([string]$Preview, [string]$Small) {
  return [ordered]@{
    setup      = (Join-Path $Preview 'DeepCarveSetup.exe')
    releaseJson = (Join-Path $Preview 'release.json')
    notes      = (Join-Path $Preview 'release-notes.txt')
    smallSetup = $Small
  }
}

function Get-DcPreviewHashes([string]$Preview, [string]$Small) {
  $h = [ordered]@{}
  $f = Get-DcPreviewFiles $Preview $Small
  foreach ($k in $f.Keys) { $h[$k] = Get-DcSha256 $f[$k] }
  return $h
}

# the commit checked out and whether the source has uncommitted changes (dist\ is ignored, so building does not count)
function Get-DcSource([string]$Root) {
  $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
  try {
    $commit = "$(& git -C $Root rev-parse HEAD 2>$null)".Trim()
    $dirty = @(& git -C $Root status --porcelain 2>$null | Where-Object { "$_".Trim() }).Count -gt 0
  } finally { $ErrorActionPreference = $eap }
  if (-not $commit) { $commit = '(no git)' }
  return [pscustomobject]@{ commit = $commit; dirty = $dirty }
}

function Write-DcStamp([string]$Preview, [string]$Small, [string]$Root, [string]$Version, $Hashes) {
  $src = Get-DcSource $Root
  $o = [ordered]@{
    result  = 'E2E OK'
    version = $Version
    commit  = $src.commit
    dirty   = $src.dirty
    date    = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    sha256  = $Hashes
  }
  [IO.File]::WriteAllText((Join-Path $Preview 'tested.json'), ($o | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
}

# Everything that must hold before -FromPreview publishes. Returns the problems (none = may publish) and what it saw.
function Test-DcPreview {
  param([string]$Preview, [string]$Small, [string]$Root, [string]$Version, [string]$Channel, [switch]$NoFonts, [switch]$AllowNoKey)
  $problems = New-Object Collections.Generic.List[string]
  $seen = New-Object Collections.Generic.List[string]
  $files = Get-DcPreviewFiles $Preview $Small
  foreach ($k in $files.Keys) { if (-not (Test-Path -LiteralPath $files[$k])) { $problems.Add("$($files[$k]) is not there.") } }
  $stampFile = Join-Path $Preview 'tested.json'
  if (-not (Test-Path -LiteralPath $stampFile)) {
    $problems.Add('dist\release-preview\tested.json is not there: tools\test-small-setup.ps1 has not passed on this preview (it writes it only on "E2E OK").')
  }
  if ($problems.Count) { return [pscustomobject]@{ Problems = $problems; Seen = $seen } }

  # 1. the bytes are the ones the end-to-end test checked
  $stamp = [IO.File]::ReadAllText($stampFile) | ConvertFrom-Json
  $now = Get-DcPreviewHashes $Preview $Small
  if ($stamp.result -ne 'E2E OK') { $problems.Add("tested.json does not say E2E OK ($($stamp.result)).") }
  foreach ($k in $now.Keys) {
    $was = "$($stamp.sha256.$k)"
    if ($was -ne $now[$k]) { $problems.Add("$($files[$k]) is not the file the end-to-end test checked (sha256 now $($now[$k]), tested $was). Run the dry run and tools\test-small-setup.ps1 again.") }
    else { $seen.Add(('{0,-34} sha256 {1}  (the file the test checked)' -f ($files[$k] -replace '^.*\\(dist\\)', '$1'), $now[$k])) }
  }
  # 2. from the source checked out now, committed
  $src = Get-DcSource $Root
  if ($stamp.dirty) { $problems.Add('The test ran while the source had uncommitted changes: commit them, then run the dry run and the test again.') }
  if ("$($stamp.commit)" -ne $src.commit) { $problems.Add("The test ran on commit $($stamp.commit), but $($src.commit) is checked out now. Run the dry run and the test again.") }
  else { $seen.Add("tested on commit $($src.commit) (no uncommitted changes: $(-not $stamp.dirty)), $($stamp.date)") }
  # 3. release.json: this version and channel, this file
  $info = [IO.File]::ReadAllText($files.releaseJson).TrimStart([char]0xFEFF) | ConvertFrom-Json
  if ("$($stamp.version)" -ne $Version) { $problems.Add("The test checked version $($stamp.version), but src\Directory.Build.props says $Version.") }
  if ("$($info.version)" -ne $Version) { $problems.Add("release.json says version $($info.version), but src\Directory.Build.props says $Version.") }
  if ("$($info.channel)" -ne $Channel) { $problems.Add("release.json says channel $($info.channel), not $Channel.") }
  if ("$($info.file)" -ne 'DeepCarveSetup.exe') { $problems.Add("release.json names the file $($info.file), not DeepCarveSetup.exe.") }
  if ("$($info.sha256)" -ne $now.setup -or [int64]$info.size -ne (Get-Item -LiteralPath $files.setup).Length) { $problems.Add('release.json''s size or SHA-256 is not that of dist\release-preview\DeepCarveSetup.exe.') }
  # 4. inside the setup: the add-on files, this version, the update key, no MLC fonts with -NoFonts
  $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
  $look = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'release-preview.ps1') -Inspect $files.setup 2>&1 | ForEach-Object { "$_" })
  $ErrorActionPreference = $eap
  $val = @{}; foreach ($l in $look) { if ($l -match '^(\w+)=(.*)$') { $val[$Matches[1]] = $Matches[2] } }
  if ($val['payload'] -ne 'True') { $problems.Add('dist\release-preview\DeepCarveSetup.exe holds no add-on files (payload.zip): the small setup for the website must never be published as a release. ' + ($look -join ' ')) }
  else {
    if ($val['addon'] -ne $Version) { $problems.Add("The add-on inside is version '$($val['addon'])', not $Version.") }
    if ($NoFonts -and $val['mlc'] -ne '0') { $problems.Add("-NoFonts, but the setup carries $($val['mlc']) files in DeepCarve/Fonts/MLC.") }
    if ($val['key'] -ne 'True' -and -not $AllowNoKey) { $problems.Add('The add-on inside has no update key, so it could never update itself (or add -AllowNoKey).') }
    $seen.Add("inside: add-on $($val['addon']), $($val['files']) files, " + $(if ($val['mlc'] -eq '0') { 'no MLC fonts' } else { "$($val['mlc']) MLC font files" }) + ', update key ' + $(if ($val['key'] -eq 'True') { 'embedded (not printed)' } else { 'MISSING' }))
  }
  return [pscustomobject]@{ Problems = $problems; Seen = $seen; Notes = [IO.File]::ReadAllText($files.notes).TrimStart([char]0xFEFF) }
}

# ---- the Trial edition (2026-12-11) ----------------------------------------------------------------------------------

# The registration setup a Trial release carries as DeepCarveRegister.exe (the file deepcarve.design hands the public):
# no download key in its bytes (tools\check-no-key.ps1), the registration marker, no add-on files, this version, the
# Trial setup's own code and the trial public key built in. Returns the problems (none = may publish) and what it saw.
function Test-DcRegisterSetup {
  param([string]$Exe, [string]$Version)
  $problems = New-Object Collections.Generic.List[string]
  $seen = New-Object Collections.Generic.List[string]
  $leaf = Split-Path $Exe -Leaf
  if (-not (Test-Path -LiteralPath $Exe)) { $problems.Add("$Exe is not there."); return [pscustomobject]@{ Problems = $problems; Seen = $seen } }
  $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
  # the key check prints one line and never the key; exit 1 when one is inside
  $noKey = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-no-key.ps1') -Exe $Exe 2>&1 | ForEach-Object { "$_" })
  $noKeyExit = $LASTEXITCODE
  $look = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'release-preview.ps1') -InspectRegister $Exe 2>&1 | ForEach-Object { "$_" })
  $ErrorActionPreference = $eap
  if ($noKeyExit -ne 0) { $problems.Add("$leaf carries a download key: " + ($noKey -join ' ')) } else { $seen.Add('key check: ' + ($noKey -join ' ')) }
  $val = @{}; foreach ($l in $look) { if ($l -match '^(\w+)=(.*)$') { $val[$Matches[1]] = $Matches[2] } }
  if ($val['register'] -ne 'True') { $problems.Add("$leaf has no registration marker (DeepCarve.register): it is not the registration setup. " + ($look -join ' ')) }
  if ($val['payload'] -ne 'False') { $problems.Add("$leaf carries add-on files (payload.zip): the registration setup must not.") }
  if ($val['updatekey'] -ne 'False') { $problems.Add("$leaf carries the resource DeepCarve.update.key.") }
  if ($val['version'] -ne $Version) { $problems.Add("$leaf is version '$($val['version'])', not $Version.") }
  if ($val['trial'] -ne 'True') { $problems.Add("$leaf is not the Trial edition's registration setup (no trial start / TrialFolderAccess inside).") }
  if ($val['trialkey'] -ne 'True') { $problems.Add("$leaf has no trial public key built in.") }
  if (-not $problems.Count) { $seen.Add("inside ${leaf}: the registration marker, the Trial edition (trial start inside), version $($val['version']), the trial public key, no add-on files, no key resource") }
  return [pscustomobject]@{ Problems = $problems; Seen = $seen }
}

# The Trial setup and EVERY file in its payload.zip (owner, 2026-12-12: no GitHub key in any Trial file): tools\check-no-key.ps1
# on the setup's own bytes and, through -Zip, on each file inside (the key as text, UTF-16 or embedded, the key resource,
# and in programs the key-reading code). Returns the problems (none = no key anywhere) and what it saw.
function Test-DcTrialSetupKeys {
  param([string]$Exe)
  $problems = New-Object Collections.Generic.List[string]
  $seen = New-Object Collections.Generic.List[string]
  $leaf = Split-Path $Exe -Leaf
  if (-not (Test-Path -LiteralPath $Exe)) { $problems.Add("$Exe is not there."); return [pscustomobject]@{ Problems = $problems; Seen = $seen } }
  $zipOut = Join-Path ([IO.Path]::GetTempPath()) ('deepcarve-trial-payload-' + [Guid]::NewGuid().ToString('N') + '.zip')
  $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
  try {
    $noKey = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-no-key.ps1') -Exe $Exe 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) { $problems.Add("$leaf carries a download key: " + ($noKey -join ' ')) } else { $seen.Add("key check ${leaf}: " + ($noKey -join ' ')) }
    $got = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'release-preview.ps1') -ExtractPayload $Exe -To $zipOut 2>&1 | ForEach-Object { "$_" })
    if (($got -join ' ') -notmatch 'payload=True' -or -not (Test-Path -LiteralPath $zipOut)) { $problems.Add("$leaf holds no payload.zip to look through. " + ($got -join ' ')) }
    else {
      $inZip = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-no-key.ps1') -Zip $zipOut 2>&1 | ForEach-Object { "$_" })
      if ($LASTEXITCODE -ne 0) { $problems.Add("a file inside $leaf carries a download key: " + ($inZip -join ' ')) } else { $seen.Add("key check inside ${leaf}: " + ($inZip -join ' ')) }
    }
  } finally {
    $ErrorActionPreference = $eap
    Remove-Item -LiteralPath $zipOut -Force -ErrorAction SilentlyContinue
  }
  return [pscustomobject]@{ Problems = $problems; Seen = $seen }
}

function Get-DcTrialPreviewFiles([string]$Preview) {
  return [ordered]@{
    setup       = (Join-Path $Preview 'DeepCarveSetup-Trial.exe')
    register    = (Join-Path $Preview 'DeepCarveRegister.exe')
    releaseJson = (Join-Path $Preview 'release-trial.json')
    notes       = (Join-Path $Preview 'release-notes.txt')
  }
}

# written by publish-release.ps1 -Edition Trial -DryRun, only after all of its checks passed
function Write-DcTrialStamp([string]$Preview, [string]$Root, [string]$Version) {
  $src = Get-DcSource $Root
  $h = [ordered]@{}
  $f = Get-DcTrialPreviewFiles $Preview
  foreach ($k in $f.Keys) { $h[$k] = Get-DcSha256 $f[$k] }
  $o = [ordered]@{ result = 'DRY RUN OK'; version = $Version; commit = $src.commit; dirty = $src.dirty
    date = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ'); sha256 = $h }
  [IO.File]::WriteAllText((Join-Path $Preview 'dryrun.json'), ($o | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
}

# Everything that must hold before -Edition Trial -FromPreview publishes the dry run's files.
function Test-DcTrialPreview {
  param([string]$Preview, [string]$Root, [string]$Version, [string]$Channel, [switch]$NoFonts, [switch]$AllowNoKey)
  $problems = New-Object Collections.Generic.List[string]
  $seen = New-Object Collections.Generic.List[string]
  $files = Get-DcTrialPreviewFiles $Preview
  foreach ($k in $files.Keys) { if (-not (Test-Path -LiteralPath $files[$k])) { $problems.Add("$($files[$k]) is not there.") } }
  $stampFile = Join-Path $Preview 'dryrun.json'
  if (-not (Test-Path -LiteralPath $stampFile)) { $problems.Add('dist\release-preview-trial\dryrun.json is not there: run publish-release.ps1 -Edition Trial -DryRun first (it writes it only when all its checks pass).') }
  if ($problems.Count) { return [pscustomobject]@{ Problems = $problems; Seen = $seen } }

  # 1. the bytes are the ones the dry run made and checked
  $stamp = [IO.File]::ReadAllText($stampFile) | ConvertFrom-Json
  if ($stamp.result -ne 'DRY RUN OK') { $problems.Add("dryrun.json does not say DRY RUN OK ($($stamp.result)).") }
  foreach ($k in $files.Keys) {
    $now = Get-DcSha256 $files[$k]
    $was = "$($stamp.sha256.$k)"
    if ($was -ne $now) { $problems.Add("$($files[$k]) is not the file the dry run made (sha256 now $now, dry run $was). Run the dry run again.") }
    else { $seen.Add(('{0,-44} sha256 {1}  (the dry run''s file)' -f ($files[$k] -replace '^.*\\(dist\\)', '$1'), $now)) }
  }
  # 2. from the source checked out now, committed
  $src = Get-DcSource $Root
  if ($stamp.dirty) { $problems.Add('The dry run ran while the source had uncommitted changes: commit them, then run the dry run again.') }
  if ($src.dirty) { $problems.Add('The source has uncommitted changes now: commit them, then run the dry run again.') }
  if ("$($stamp.commit)" -ne $src.commit) { $problems.Add("The dry run ran on commit $($stamp.commit), but $($src.commit) is checked out now. Run the dry run again.") }
  else { $seen.Add("dry run on commit $($src.commit) (no uncommitted changes: $(-not $stamp.dirty)), $($stamp.date)") }
  # 3. release-trial.json: this version and channel, both files with their size and SHA-256
  $info = [IO.File]::ReadAllText($files.releaseJson).TrimStart([char]0xFEFF) | ConvertFrom-Json
  if ("$($stamp.version)" -ne $Version) { $problems.Add("The dry run built version $($stamp.version), but src\Directory.Build.props says $Version.") }
  if ("$($info.version)" -ne $Version) { $problems.Add("release-trial.json says version $($info.version), but src\Directory.Build.props says $Version.") }
  if ("$($info.channel)" -ne $Channel) { $problems.Add("release-trial.json says channel $($info.channel), not $Channel.") }
  if ("$($info.file)" -ne 'DeepCarveSetup-Trial.exe') { $problems.Add("release-trial.json names the file $($info.file), not DeepCarveSetup-Trial.exe.") }
  if ("$($info.sha256)" -ne (Get-DcSha256 $files.setup) -or [int64]$info.size -ne (Get-Item -LiteralPath $files.setup).Length) { $problems.Add('release-trial.json''s size or SHA-256 is not that of DeepCarveSetup-Trial.exe.') }
  if ("$($info.register.file)" -ne 'DeepCarveRegister.exe' -or "$($info.register.sha256)" -ne (Get-DcSha256 $files.register) -or [int64]$info.register.size -ne (Get-Item -LiteralPath $files.register).Length) {
    $problems.Add('release-trial.json''s register entry (file, size, SHA-256) is not that of DeepCarveRegister.exe.')
  }
  # 4. inside the Trial setup: the add-on files with the trial gate, this version, NO update key (2026-12-12), no MLC fonts with -NoFonts
  $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
  $look = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'release-preview.ps1') -Inspect $files.setup 2>&1 | ForEach-Object { "$_" })
  $ErrorActionPreference = $eap
  $val = @{}; foreach ($l in $look) { if ($l -match '^(\w+)=(.*)$') { $val[$Matches[1]] = $Matches[2] } }
  if ($val['payload'] -ne 'True') { $problems.Add('DeepCarveSetup-Trial.exe holds no add-on files (payload.zip). ' + ($look -join ' ')) }
  else {
    if ($val['gate'] -ne 'True') { $problems.Add('DeepCarveSetup-Trial.exe carries no trial gate (DeepCarve/DeepCarveLicense.dll): it is not the Trial edition.') }
    if ($val['addon'] -ne $Version) { $problems.Add("The add-on inside is version '$($val['addon'])', not $Version.") }
    if ($NoFonts -and $val['mlc'] -ne '0') { $problems.Add("-NoFonts, but the setup carries $($val['mlc']) files in DeepCarve/Fonts/MLC.") }
    # the Trial edition carries no GitHub key (its updates come from deepcarve.design): a key resource is a stop
    if ($val['key'] -ne 'False' -or $val['licensekey'] -ne 'False') { $problems.Add('The add-on inside carries the update key resource (DeepCarve.update.key): the Trial edition must carry no GitHub key.') }
    $seen.Add("inside DeepCarveSetup-Trial.exe: add-on $($val['addon']), $($val['files']) files, trial gate " + $(if ($val['gate'] -eq 'True') { 'inside' } else { 'MISSING' }) + ', ' + $(if ($val['mlc'] -eq '0') { 'no MLC fonts' } else { "$($val['mlc']) MLC font files" }) + ', ' + $(if ($val['key'] -eq 'False' -and $val['licensekey'] -eq 'False') { 'no update key' } else { 'UPDATE KEY INSIDE' }))
  }
  # 4b. no key in the Trial setup's bytes or in any file of its payload.zip
  $keys = Test-DcTrialSetupKeys -Exe $files.setup
  foreach ($p in $keys.Problems) { $problems.Add($p) }
  foreach ($s in $keys.Seen) { $seen.Add($s) }
  # 5. the registration setup
  $reg = Test-DcRegisterSetup -Exe $files.register -Version $Version
  foreach ($p in $reg.Problems) { $problems.Add($p) }
  foreach ($s in $reg.Seen) { $seen.Add($s) }
  return [pscustomobject]@{ Problems = $problems; Seen = $seen; Notes = [IO.File]::ReadAllText($files.notes).TrimStart([char]0xFEFF) }
}
