# Self-test of the -FromPreview gate (tools\release-preview.ps1), 2026-12-10. Not shipped; nothing is published, signed in
# or installed, and dist\release-preview is only read: each case works on a copy in the temp folder.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoFonts -Bump none -DryRun -Notes "..."
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\test-release-preview.ps1
#
# The tested files pass; a setup, release.json, notes or small setup that is not the one stamped, a stamp from another
# commit or from uncommitted source, no stamp, another version or channel, and a release that is the small setup (no
# add-on files) are each refused. Also: publish-release.ps1 refuses -FromPreview with -DryRun or -Bump patch before
# doing anything. Prints "release preview gate OK"; exit code 1 when anything failed.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'release-preview.ps1')
$src = Join-Path $root 'dist\release-preview'
$srcSmall = Join-Path $root 'dist\DeepCarveSetup.exe'
foreach ($f in (Join-Path $src 'DeepCarveSetup.exe'), (Join-Path $src 'release.json'), (Join-Path $src 'release-notes.txt'), $srcSmall) {
  if (-not (Test-Path -LiteralPath $f)) { throw "$f is not there. Make it first: tools\publish-release.ps1 -NoFonts -Bump none -DryRun" }
}
$ver = [regex]::Match([IO.File]::ReadAllText((Join-Path $root 'src\Directory.Build.props')), '<Version>([^<]+)</Version>').Groups[1].Value
$head = (Get-DcSource $root).commit
$base = Join-Path ([IO.Path]::GetTempPath()) ('deepcarve-gate-' + [guid]::NewGuid().ToString('N'))
$bad = 0
$n = 0

# a fresh copy of the preview and the small setup, stamped as a passed test on the commit checked out, clean source
function New-Case([scriptblock]$change = $null, [switch]$NoStamp) {
  $script:n++
  $d = Join-Path $base ("case$script:n")
  $p = Join-Path $d 'release-preview'
  New-Item -ItemType Directory -Force $p | Out-Null
  foreach ($f in 'DeepCarveSetup.exe', 'release.json', 'release-notes.txt') { Copy-Item -LiteralPath (Join-Path $src $f) -Destination $p }
  $s = Join-Path $d 'DeepCarveSetup.exe'
  Copy-Item -LiteralPath $srcSmall -Destination $s
  if (-not $NoStamp) {
    Write-DcStamp $p $s $root $ver (Get-DcPreviewHashes $p $s)
    $st = [IO.File]::ReadAllText((Join-Path $p 'tested.json')) | ConvertFrom-Json
    $st.commit = $head; $st.dirty = $false
    [IO.File]::WriteAllText((Join-Path $p 'tested.json'), ($st | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
  }
  if ($change) { & $change $p $s }
  return [pscustomobject]@{ Preview = $p; Small = $s }
}
function Edit-Stamp([string]$p, [scriptblock]$edit) {
  $st = [IO.File]::ReadAllText((Join-Path $p 'tested.json')) | ConvertFrom-Json
  & $edit $st
  [IO.File]::WriteAllText((Join-Path $p 'tested.json'), ($st | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
}
function Write-Json([string]$p, [hashtable]$set) {
  $j = [IO.File]::ReadAllText((Join-Path $p 'release.json')) | ConvertFrom-Json
  foreach ($k in $set.Keys) { $j.$k = $set[$k] }
  [IO.File]::WriteAllText((Join-Path $p 'release.json'), ($j | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
}
function Test-Case([string]$what, $case, [string]$expect, [string]$Version = $ver, [string]$Channel = 'beta') {
  $g = Test-DcPreview -Preview $case.Preview -Small $case.Small -Root $root -Version $Version -Channel $Channel -NoFonts
  $all = ($g.Problems -join ' | ')
  if (-not $expect) { $ok = $g.Problems.Count -eq 0 } else { $ok = $g.Problems.Count -gt 0 -and $all -like "*$expect*" }
  if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:bad++ }
  if (-not $ok -or -not $expect) { foreach ($l in $g.Seen) { '          ' + $l }; foreach ($p in $g.Problems) { '          problem: ' + $p } }
}

try {
  "Gate on copies of $src (version $ver, commit $head):"
  Test-Case 'the files the test stamped pass (version, channel, add-on inside, no MLC fonts, key)' (New-Case) ''
  Test-Case 'a rebuilt DeepCarveSetup.exe (one byte different) is refused' (New-Case { param($p, $s)
      $b = [IO.File]::ReadAllBytes((Join-Path $p 'DeepCarveSetup.exe')); $b[$b.Length - 1] = $b[$b.Length - 1] -bxor 1
      [IO.File]::WriteAllBytes((Join-Path $p 'DeepCarveSetup.exe'), $b) }) 'DeepCarveSetup.exe is not the file the end-to-end test checked'
  Test-Case 'a rebuilt setup with a matching new release.json is still refused (not the tested bytes)' (New-Case { param($p, $s)
      $b = [IO.File]::ReadAllBytes((Join-Path $p 'DeepCarveSetup.exe')); $b[$b.Length - 1] = $b[$b.Length - 1] -bxor 1
      [IO.File]::WriteAllBytes((Join-Path $p 'DeepCarveSetup.exe'), $b)
      Write-Json $p @{ sha256 = (Get-DcSha256 (Join-Path $p 'DeepCarveSetup.exe')) } }) 'release.json is not the file the end-to-end test checked'
  Test-Case 'a release.json written again (other date) is refused' (New-Case { param($p, $s) Write-Json $p @{ date = '2030-01-01T00:00:00Z' } }) 'release.json is not the file'
  Test-Case 'other notes than the tested ones are refused' (New-Case { param($p, $s) [IO.File]::WriteAllText((Join-Path $p 'release-notes.txt'), 'other notes') }) 'release-notes.txt is not the file'
  Test-Case 'a rebuilt small setup (website file) is refused' (New-Case { param($p, $s) [IO.File]::AppendAllText($s, 'x') }) 'DeepCarveSetup.exe is not the file the end-to-end test checked'
  Test-Case 'no tested.json (test not run or failed) is refused' (New-Case -NoStamp) 'tested.json is not there'
  Test-Case 'a stamp that does not say E2E OK is refused' (New-Case { param($p, $s) Edit-Stamp $p { param($st) $st.result = 'E2E FAILED' } }) 'does not say E2E OK'
  Test-Case 'a stamp from another commit is refused' (New-Case { param($p, $s) Edit-Stamp $p { param($st) $st.commit = '0000000000000000000000000000000000000000' } }) 'is checked out now'
  Test-Case 'a stamp from uncommitted source is refused' (New-Case { param($p, $s) Edit-Stamp $p { param($st) $st.dirty = $true } }) 'uncommitted changes'
  Test-Case 'another version in src\Directory.Build.props is refused' (New-Case) 'but src\Directory.Build.props says 0.1.99' -Version '0.1.99'
  Test-Case 'another channel than release.json''s is refused' (New-Case) 'not stable' -Channel 'stable'
  Test-Case 'the small setup published as the release (no add-on files) is refused, even when stamped' (New-Case { param($p, $s)
      Copy-Item -LiteralPath $s -Destination (Join-Path $p 'DeepCarveSetup.exe') -Force
      Write-Json $p @{ sha256 = (Get-DcSha256 (Join-Path $p 'DeepCarveSetup.exe')); size = (Get-Item -LiteralPath (Join-Path $p 'DeepCarveSetup.exe')).Length }
      Write-DcStamp $p $s $root $ver (Get-DcPreviewHashes $p $s)
      Edit-Stamp $p { param($st) $st.commit = $head; $st.dirty = $false } }) 'holds no add-on files'

  # publish-release.ps1 refuses the mixes that could rebuild or re-version, before it does anything
  $pub = Join-Path $PSScriptRoot 'publish-release.ps1'
  foreach ($c in @(@('-FromPreview', '-DryRun'), @('-FromPreview', '-Bump', 'patch'))) {
    $ErrorActionPreference = 'Continue'
    $o = (& powershell -NoProfile -ExecutionPolicy Bypass -File $pub -NoFonts @c 2>&1 | ForEach-Object { "$_" }) -join ' '
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    $ok = $code -ne 0 -and $o -match 'FromPreview' -and $o -notmatch 'Version: \d|check-build|Published'
    if ($ok) { "  ok    publish-release.ps1 $($c -join ' ') stops at once" } else { "  FAIL  publish-release.ps1 $($c -join ' ') (exit $code): $o"; $bad++ }
  }
}
finally {
  Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue
}
if ($bad) { "release preview gate: FAILED ($bad)"; exit 1 } else { 'release preview gate OK' }
