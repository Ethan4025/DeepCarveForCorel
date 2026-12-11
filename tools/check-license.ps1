# Branch convention-trial only (docs\Trial-Merge.md): builds the trial gate (src\DeepCarveLicense -> DeepCarveLicense.dll,
# src\DeepCarveLicenseHelper -> DeepCarveLicenseHelper.exe) into a private folder, then runs its self-test in a separate
# PowerShell: the key check (good, wrong kind, wrong key, wrong machine, expired, revoked, tampered signature, offline
# grace, clock set back, the 6-hour check-in, the subscription) against a made-up website, and the removal / restore in a
# temp folder. Never calls deepcarve.design or deepcarve.online; never touches the real add-on, license or settings folders.
# Also checks the prompt's workspace files (Locked\*.xslt). Called at the end of tools\check-build.ps1; can run alone:
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-license.ps1 -Name lic
param([string]$Name = 'check')
$ErrorActionPreference = 'Continue'
$root = Split-Path $PSScriptRoot -Parent
$dir  = Join-Path ([IO.Path]::GetTempPath()) ("deepcarve-check-" + $Name + '-license')
if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue }
New-Item -ItemType Directory -Force $dir | Out-Null
$errors = @()
foreach ($p in 'DeepCarveLicense', 'DeepCarveLicenseHelper') {
  $proj = Join-Path $root "src\$p\$p.csproj"
  $o = & 'C:\Program Files\dotnet\dotnet.exe' build $proj -c Debug -o $dir --nologo -v q -clp:NoSummary 2>&1 | Out-String
  $code = $LASTEXITCODE
  $e = @($o -split "`r?`n" | Where-Object { $_ -match ': error ' } | ForEach-Object { ($_ -replace [regex]::Escape($root + '\src\'), '') -replace '\s*\[[^\]]*\.csproj\]$', '' } | Select-Object -Unique)
  if ($code -and -not $e.Count) { $e += "$($p).csproj: error : the build failed with no compiler error (exit $code)" }
  $errors += $e
}
if ($errors.Count) { $errors; "license build FAILED ($($errors.Count) errors)"; return }
'license build OK'

$test = @'
param([string]$Dir, [string]$Root)
$ErrorActionPreference = 'Stop'
$bad = @()
try {
  $asm = [Reflection.Assembly]::LoadFrom((Join-Path $Dir 'DeepCarveLicense.dll'))
  $fails = @($asm.GetType('DeepCarve.Licensing.LicenseSelfTest', $true).GetMethod('SelfTest').Invoke($null, @()))
  $bad += $fails | ForEach-Object { "license self-test FAILED: $_" }
  if (-not $asm.GetType('DeepCarve.Licensing.LockedDocker')) { $bad += 'license check: the prompt docker DeepCarve.Licensing.LockedDocker is missing' }
  $gate = $asm.GetType('DeepCarve.Licensing.LicenseGate', $true)
  $hasKey = $gate.GetProperty('HasKey').GetValue($null)
  "license gate: " + $(if ($hasKey) { 'ON (trial public key built in)' } else { 'off in this build (no trial public key yet: nothing is locked or removed)' })
} catch { $bad += 'license self-test not run: ' + $(if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message }) }
# the prompt's workspace files: well-formed, hosting the prompt in the DeepCarve Orders docker's place
try {
  $locked = Get-Content (Join-Path $Root 'src\DeepCarveLicense\Locked\AppUI.xslt') -Raw
  [void][xml]$locked; [void][xml](Get-Content (Join-Path $Root 'src\DeepCarveLicense\Locked\UserUI.xslt') -Raw)
  $normal = Get-Content (Join-Path $Root 'src\DeepCarveForCorel\Addon\AppUI.xslt') -Raw
  if ($locked -notmatch 'hostedType="Addons\\DeepCarve\\DeepCarveLicense\.dll,DeepCarve\.Licensing\.LockedDocker"') { $bad += 'locked workspace: AppUI.xslt does not host DeepCarve.Licensing.LockedDocker' }
  if ($locked -notmatch 'dockerData guid="e6ab395f-e56f-403b-a33b-770406ce73fb"' -or $normal -notmatch 'dockerData guid="e6ab395f-e56f-403b-a33b-770406ce73fb"') { $bad += 'locked workspace: the prompt is not in the DeepCarve Orders docker''s place' }
  if ($locked -match 'DeepCarve\.dll') { $bad += 'locked workspace: AppUI.xslt still names DeepCarve.dll (removed with the working files)' }
} catch { $bad += 'locked workspace: ' + $_.Exception.Message }
if ($bad.Count) { $bad } else { 'license self-test OK' }
'@
$script = Join-Path $dir 'licensetest.ps1'
[IO.File]::WriteAllText($script, $test)
& powershell -NoProfile -ExecutionPolicy Bypass -File $script -Dir $dir -Root $root
