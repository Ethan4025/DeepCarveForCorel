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
# Nothing here prints a key: only whether a resource of that name is there.
param([string]$Inspect = '')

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
      $dll = $zip.GetEntry('DeepCarve/DeepCarve.dll')
      if ($dll) {
        $ds = New-Object IO.MemoryStream
        $s = $dll.Open(); try { $s.CopyTo($ds) } finally { $s.Dispose() }
        $d = [Reflection.Assembly]::ReflectionOnlyLoad($ds.ToArray())
        'addon=' + $d.GetName().Version.ToString(3)
        'key=' + (@($d.GetManifestResourceNames()) -contains 'DeepCarve.update.key')
      } else { 'addon=(no DeepCarve/DeepCarve.dll)'; 'key=False' }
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
