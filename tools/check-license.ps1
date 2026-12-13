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
# the Trial add-on's updates and the restore without a GitHub key (2026-12-12): against a made-up deepcarve.design and
# deepcarve.online on 127.0.0.1 (the proposed /api/trial/update and /api/full/restore)
$upd = @()
try {
  $upd += @($asm.GetType('DeepCarve.Licensing.TrialUpdateSelfTest', $true).GetMethod('SelfTest').Invoke($null, @())) | ForEach-Object { "trial update and restore FAILED: $_" }
} catch { $upd += 'trial update and restore not run: ' + $(if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message }) }
if ($upd.Count) { $upd } else { 'trial update and restore OK' }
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
    # the Trial builds carry no GitHub key (owner, 2026-12-12): tools\check-no-key.ps1 with a made-up key on the Trial
    # add-on, DeepCarveLicense.dll, its helper and the Trial setup (no key resource, no key-reading code, not the key),
    # and on a payload.zip of them (each file inside looked through, as make-setup.ps1 and publish-release.ps1 do)
    $keyScan = @()
    try {
      $madeKey = Join-Path $dir 'made-up-key.txt'
      [IO.File]::WriteAllText($madeKey, "selftest-not-a-real-key-trialscan`r`n")
      $built = @((Join-Path $trialDir 'bin\Debug\net48\DeepCarve.dll'), (Join-Path $dir 'DeepCarveLicense.dll'), (Join-Path $dir 'DeepCarveLicenseHelper.exe'))
      $built += @(Get-ChildItem -LiteralPath (Join-Path $dir 'setup') -Recurse -Filter 'DeepCarveSetup.exe' -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match '\\bin\\' } | Select-Object -First 1 | ForEach-Object { $_.FullName })
      if ($built.Count -lt 4) { $keyScan += 'trial build key scan: the Trial setup build was not found' }
      $payload = Join-Path $dir 'trial-payload.zip'
      if (Test-Path -LiteralPath $payload) { Remove-Item -LiteralPath $payload -Force }
      Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
      $z = [IO.Compression.ZipFile]::Open($payload, 'Create')
      try { foreach ($b in $built) { if (Test-Path -LiteralPath $b) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $b, 'DeepCarve/' + (Split-Path $b -Leaf)) } } } finally { $z.Dispose() }
      $noKeyScript = Join-Path $PSScriptRoot 'check-no-key.ps1'
      foreach ($b in $built) {
        $o = "$(& powershell -NoProfile -ExecutionPolicy Bypass -File $noKeyScript -Exe $b -KeyFile $madeKey)"
        if ($LASTEXITCODE -ne 0) { $keyScan += "trial build key scan: $o" }
      }
      $o = "$(& powershell -NoProfile -ExecutionPolicy Bypass -File $noKeyScript -Zip $payload -KeyFile $madeKey)"
      if ($LASTEXITCODE -ne 0) { $keyScan += "trial build key scan: $o" }
      # and it does find what it looks for: the Full check build carries the key-reading code
      $fullDll = Join-Path ([IO.Path]::GetTempPath()) ("deepcarve-check-" + $Name + '\bin\Debug\net48\DeepCarve.dll')
      if (Test-Path -LiteralPath $fullDll) {
        $o = "$(& powershell -NoProfile -ExecutionPolicy Bypass -File $noKeyScript -Exe $fullDll -KeyFile $madeKey)"
        if ($LASTEXITCODE -ne 1 -or $o -notlike '*the key code (UpdateKey)*') { $keyScan += 'trial build key scan: the key-reading code in the Full build is not found (' + $o + ')' }
      } else { $keyScan += 'trial build key scan: the Full check build was not found' }
      Remove-Item -LiteralPath $madeKey, $payload -Force -ErrorAction SilentlyContinue
    } catch { $keyScan += 'trial build key scan: stopped: ' + $_.Exception.Message }
    if ($keyScan.Count) { $keyScan } else { 'trial build key scan OK' }

    # the Trial edition's host pin (owner, 2026-12-12; tools\check-hosts.ps1): DeepCarve Files built as the Trial edition
    # too (check-build.ps1's files project, against the Trial DeepCarve.dll), then every string literal of the Trial
    # sources, the add-on's pages, and the compiled Trial add-on, gate, helper, setup and DeepCarve Files: only
    # download.deepcarve.design, deepcarve.online, api.deepcarve.online and GitHub's signed file hosts are network hosts
    $pinProblems = @()
    $filesProj = Join-Path ([IO.Path]::GetTempPath()) ("deepcarve-check-" + $Name + '\files\files.csproj')
    $trialFilesExe = $null
    if (Test-Path -LiteralPath $filesProj) {
      $trialFiles = Join-Path $dir 'files'
      New-Item -ItemType Directory -Force $trialFiles | Out-Null
      $fullDllPath = Join-Path ([IO.Path]::GetTempPath()) ("deepcarve-check-" + $Name + '\bin\Debug\net48\DeepCarve.dll')
      $fp = [IO.File]::ReadAllText($filesProj).Replace($fullDllPath, (Join-Path $trialDir 'bin\Debug\net48\DeepCarve.dll'))
      [IO.File]::WriteAllText((Join-Path $trialFiles 'files.csproj'), $fp)
      $o = & 'C:\Program Files\dotnet\dotnet.exe' build (Join-Path $trialFiles 'files.csproj') -c Debug --nologo -v q -clp:NoSummary -p:DeepCarveEdition=Trial 2>&1 | Out-String
      if ($LASTEXITCODE) { $pinProblems += 'trial host pin: the Trial DeepCarve Files build failed: ' + (($o -split "`r?`n" | Where-Object { $_ -match ': error ' } | Select-Object -First 3) -join ' | ') }
      $trialFilesExe = @(Get-ChildItem -LiteralPath $trialFiles -Recurse -Filter 'DeepCarveFiles.exe' -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match '\\bin\\' } | Select-Object -First 1 | ForEach-Object { $_.FullName })
    } else { $pinProblems += 'trial host pin: check-build.ps1 did not write its DeepCarve Files project' }
    if (-not $trialFilesExe) { $pinProblems += 'trial host pin: the Trial DeepCarve Files build was not found' }
    if ($pinProblems.Count) { $pinProblems }
    else {
      $pinBins = @($built) + @($trialFilesExe)
      & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-hosts.ps1') -Binaries ($pinBins -join '|')
    }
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
