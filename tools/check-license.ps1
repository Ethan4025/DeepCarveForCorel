# The Trial edition only (-p:DeepCarveEdition=Trial; docs\Trial-Merge.md): builds the trial gate (src\DeepCarveLicense -> DeepCarveLicense.dll,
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
  $o = & 'C:\Program Files\dotnet\dotnet.exe' build $proj -c Debug -o $dir --nologo -v q -clp:NoSummary -p:DeepCarveEdition=Trial 2>&1 | Out-String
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
  "license gate: " + $(if ($hasKey) { 'ON (trial public key built in)' } else { 'OFF in this build (src\Licensing\TrialPublicKey.cs has no trial public key built in: nothing is locked or removed)' })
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
# the registration setup's trial start (phone check -> key -> download) against a made-up deepcarve.design on 127.0.0.1
$signup = @()
try {
  $signup += @($asm.GetType('DeepCarve.Licensing.TrialSignupSelfTest', $true).GetMethod('SelfTest').Invoke($null, @())) | ForEach-Object { "installer trial flow FAILED: $_" }
} catch { $signup += 'installer trial flow not run: ' + $(if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message }) }
if ($signup.Count) { $signup } else { 'installer trial flow OK' }
'@
$script = Join-Path $dir 'licensetest.ps1'
[IO.File]::WriteAllText($script, $test)
& powershell -NoProfile -ExecutionPolicy Bypass -File $script -Dir $dir -Root $root

# ---- the two editions (docs\Trial-Merge.md, "Two editions on main") -------------------------------------------------
# 1. The add-on built as the Trial edition: the same private project check-build.ps1 wrote (deepcarve-check-<Name>\
#    check.csproj), copied to its own folder and built with -p:DeepCarveEdition=Trial, then its self-tests:
#    LicensePolicySelfTest (the Trial policy through the trial gate on a throw-away key), UpdateSelfTest (release.json,
#    tags and assets under the Trial names: trial-v, DeepCarveSetup-Trial.exe, release-trial.json) and SetupFlowSelfTest
#    (the whole download from a made-up releases server under the Trial names, the checks of size, SHA-256 and the files
#    inside, the install into temp folders). The Full build runs the same three in check-build.ps1.
$checkProj = Join-Path ([IO.Path]::GetTempPath()) ("deepcarve-check-" + $Name + '\check.csproj')
$trialDir = Join-Path $dir 'addon'
if (-not (Test-Path -LiteralPath $checkProj)) { 'trial add-on build not run: check-build.ps1 did not write its project' }
else {
  New-Item -ItemType Directory -Force $trialDir | Out-Null
  Copy-Item -LiteralPath $checkProj -Destination (Join-Path $trialDir 'check.csproj') -Force
  $o = & 'C:\Program Files\dotnet\dotnet.exe' build (Join-Path $trialDir 'check.csproj') -c Debug --nologo -v q -clp:NoSummary -p:DeepCarveEdition=Trial 2>&1 | Out-String
  $code = $LASTEXITCODE
  $e = @($o -split "`r?`n" | Where-Object { $_ -match ': error ' } | ForEach-Object { ($_ -replace [regex]::Escape($root + '\src\'), '') -replace '\s*\[[^\]]*\.csproj\]$', '' } | Select-Object -Unique)
  if ($code -and -not $e.Count) { $e += "check.csproj: error : the Trial build failed with no compiler error (exit $code)" }
  # setup built as the Trial edition too (the registration setup and the Trial full setup are): check-build.ps1's setup project
  $setupProj = Join-Path ([IO.Path]::GetTempPath()) ("deepcarve-check-" + $Name + '\setup\setup.csproj')
  if (Test-Path -LiteralPath $setupProj) {
    $trialSetup = Join-Path $dir 'setup'
    New-Item -ItemType Directory -Force $trialSetup | Out-Null
    Copy-Item -LiteralPath $setupProj -Destination (Join-Path $trialSetup 'setup.csproj') -Force
    $o = & 'C:\Program Files\dotnet\dotnet.exe' build (Join-Path $trialSetup 'setup.csproj') -c Debug --nologo -v q -clp:NoSummary -p:DeepCarveEdition=Trial 2>&1 | Out-String
    $code = $LASTEXITCODE
    $se = @($o -split "`r?`n" | Where-Object { $_ -match ': error ' } | ForEach-Object { ($_ -replace [regex]::Escape($root + '\src\'), '') -replace '\s*\[[^\]]*\.csproj\]$', '' } | Select-Object -Unique)
    if ($code -and -not $se.Count) { $se += "setup.csproj: error : the Trial setup build failed with no compiler error (exit $code)" }
    $e += $se
  } else { $e += 'setup.csproj: error : check-build.ps1 did not write its setup project' }
  if ($e.Count) { $e; "trial add-on build FAILED ($($e.Count) errors)" }
  else {
    'trial add-on build OK'
    $trialTest = @'
param([string]$Dll)
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::LoadFrom($Dll)
$bad = @()
foreach ($n in 'LicensePolicySelfTest', 'UpdateSelfTest', 'SetupFlowSelfTest') {
  try {
    $m = $asm.GetType('DeepCarve.Corel.Tools.' + $n, $true).GetMethod('SelfTest', [Reflection.BindingFlags]'Public,NonPublic,Static', $null, [Type[]]@(), $null)
    $bad += @($m.Invoke($null, @())) | ForEach-Object { "trial self-test $n FAILED: $_" }
  } catch { $bad += "trial self-test $n not run: " + $(if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message }) }
}
if ($bad.Count) { $bad } else { 'trial policy, update and setup self-tests OK' }
'@
    $trialScript = Join-Path $dir 'trialtest.ps1'
    [IO.File]::WriteAllText($trialScript, $trialTest)
    & powershell -NoProfile -ExecutionPolicy Bypass -File $trialScript -Dll (Join-Path $trialDir 'bin\Debug\net48\DeepCarve.dll')
  }
}

# 2. The feature code never names an edition: only the policy folder (src\DeepCarveForCorel\Policy), src\Licensing and
#    setup may. Every .cs / .js / .html of the add-on, DeepCarve Files, src\Shared and ui is read for "trial", "edition",
#    the DEEPCARVE_TRIAL constant, the DeepCarve.Licensing namespace or the gate's class names. Not read: ui\index.html,
#    the change log page (it tells what changed, the trial included; it is not code).
$scan = @()
$pattern = '(?i)\btrial|edition|DEEPCARVE_TRIAL|DeepCarve\.Licensing|LicenseGate|TrialPolicy'
foreach ($top in 'src\DeepCarveForCorel', 'src\DeepCarveFiles', 'src\Shared', 'ui') {
  $base = Join-Path $root $top
  $files = Get-ChildItem -LiteralPath $base -Recurse -File -ErrorAction SilentlyContinue | Where-Object {
    $rel = $_.FullName.Substring($root.Length + 1)
    $_.Extension -in '.cs', '.js', '.html' -and $rel -notmatch '\\(obj|bin|node_modules)\\' -and $rel -notlike 'src\DeepCarveForCorel\Policy\*' -and $rel -ne 'ui\index.html' }
  foreach ($hit in ($files | Select-String -Pattern $pattern)) { $scan += 'edition source check: ' + $hit.Path.Substring($root.Length + 1) + ':' + $hit.LineNumber + ' names an edition or the trial gate' }
}
if ($scan.Count) { $scan } else { 'edition source check OK' }
