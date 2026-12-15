# The small setup, end to end, on this PC only (2026-12-10). Not shipped; nothing is signed in, published or installed
# in CorelDRAW. First make the release preview:
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoFonts -Bump none -DryRun
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\test-small-setup.ps1
#
# 1. Looks into the shipped small setup (dist\DeepCarveSetup.exe) without starting it: it signs in to production
#    (https://deepcarve.online/login), carries no add-on files and has a download key (never printed).
# 2. Builds tools\test-small-setup\SmallSetupE2E.cs with the small setup's own code (src\Shared\SetupFlow.cs and the rest,
#    the add-on's GitHubReleaseSource) into a test program in the temp folder, and runs it on dist\release-preview: a
#    local server on 127.0.0.1 serves release.json and DeepCarveSetup.exe, a FAKE validated sign-in goes through the
#    flow's seams, and the files are installed into temp "Corel" and "Files" folders (see the .cs file).
# Prints each check and "E2E OK"; exit code 1 when anything failed.
# 3. Only when everything passed, writes tested.json into the preview folder: the SHA-256 of DeepCarveSetup.exe,
#    release.json, release-notes.txt and the small setup, taken before the test and checked again after it, with the
#    version and git commit. publish-release.ps1 -FromPreview publishes those files only while they still match it
#    (tools\release-preview.ps1). Any run of this test first removes the old tested.json, so a failed run leaves none.
param([string]$Preview = '', [string]$Version = '', [string]$Name = 'e2e')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'release-preview.ps1')
if (-not $Preview) { $Preview = Join-Path $root 'dist\release-preview' }
Remove-Item -LiteralPath (Join-Path $Preview 'tested.json') -Force -ErrorAction SilentlyContinue
$smallSetup = Join-Path $root 'dist\DeepCarveSetup.exe'
$before = Get-DcPreviewHashes $Preview $smallSetup
if (-not $Version) {
  $Version = [regex]::Match([IO.File]::ReadAllText((Join-Path $root 'src\Directory.Build.props')), '<Version>([^<]+)</Version>').Groups[1].Value
}
foreach ($f in 'DeepCarveSetup.exe', 'release.json') {
  if (-not (Test-Path -LiteralPath (Join-Path $Preview $f))) {
    throw "$f is not in $Preview. Make it first: powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoFonts -Bump none -DryRun"
  }
}
$bad = 0

# 1. the shipped small setup, only read
$small = Join-Path $root 'dist\DeepCarveSetup.exe'
'Small setup: ' + $small
if (-not (Test-Path -LiteralPath $small)) { '  FAIL  dist\DeepCarveSetup.exe is not there (tools\make-setup.ps1 makes it)'; $bad++ }
else {
  $env:DC_E2E_SMALL = $small
  $look = & powershell -NoProfile -Command @'
$a = [Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($env:DC_E2E_SMALL))
$names = $a.GetManifestResourceNames()
'payload=' + ($names -contains 'payload.zip')
'key=' + ($names -contains 'DeepCarve.update.key')
'version=' + $a.GetName().Version.ToString(3)
foreach ($t in @(@('DeepCarve.Setup.WebSetup', 'Web'), @('DeepCarve.Shared.SessionCheck', 'ProductionWeb'), @('DeepCarve.Shared.SessionCheck', 'ProductionDomain'))) {
  try { 'const ' + $t[1] + '=' + $a.GetType($t[0], $true).GetField($t[1], [Reflection.BindingFlags]'Public,NonPublic,Static').GetRawConstantValue() }
  catch { 'const ' + $t[1] + '=(not read: ' + $_.Exception.Message + ')' }
}
'@
  $env:DC_E2E_SMALL = $null
  $look = @($look | ForEach-Object { "$_" })
  function Test-Line([bool]$ok, [string]$what) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:bad++ } }
  Test-Line ($look -contains 'payload=False') 'carries no add-on files (nothing to install without the sign-in)'
  Test-Line ($look -contains 'key=True') 'carries a download key (embedded, not printed)'
  Test-Line ($look -contains "version=$Version") "is version $Version ($(($look | Where-Object { $_ -like 'version=*' }) -replace 'version=', ''))"
  Test-Line ($look -contains 'const Web=https://deepcarve.online' -and $look -contains 'const ProductionWeb=https://deepcarve.online' -and $look -contains 'const ProductionDomain=deepcarve.online') `
    "signs in to production: $(($look | Where-Object { $_ -like 'const *' }) -join ', ')"
  # the window opens the sign-in form of that site (the add-on's own sign-in opens the same page)
  $ws = [IO.File]::ReadAllText((Join-Path $root 'src\DeepCarveSetup\WebSetup.cs'))
  Test-Line ($ws -match 'public const string Web = SessionCheck\.ProductionWeb;' -and $ws -match 'core\.Navigate\(WebSetup\.Web \+ "/login"\)' -and $ws -match 'GetCookiesAsync\(WebSetup\.Web\)') `
    'its sign-in window opens https://deepcarve.online/login and checks that site''s cookies (WebSetup.cs)'
  $session = [IO.File]::ReadAllText((Join-Path $root 'src\DeepCarveForCorel\Connection\DeepCarveSession.cs'))
  Test-Line ($session -match 'public const string WebBase = SessionCheck\.ProductionWeb;') 'the add-on signs in to the same site (DeepCarveSession.WebBase)'
}

# 2. the flow, built from the setup's own code into a test program of its own (never into src\...\obj or bin)
$dir = Join-Path ([IO.Path]::GetTempPath()) ("deepcarve-check-" + $Name)
New-Item -ItemType Directory -Force $dir | Out-Null
$src = Join-Path $root 'src'
$proj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="$src\Directory.Build.props" />
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net48</TargetFramework>
    <AssemblyName>SmallSetupE2E</AssemblyName>
    <PlatformTarget>x64</PlatformTarget>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <NoWarn>CS1591</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$PSScriptRoot\test-small-setup\SmallSetupE2E.cs" />
    <Compile Include="$src\Shared\SetupFlow.cs;$src\Shared\SetupPayload.cs;$src\Shared\SessionCheck.cs;$src\Shared\VerifiedDownload.cs;$src\Shared\UpdateArgs.cs" />
    <Compile Include="$src\DeepCarveForCorel\Updates\IUpdateSource.cs;$src\DeepCarveForCorel\Updates\GitHubReleaseSource.cs;$src\DeepCarveForCorel\Updates\ReleaseInfo.cs;$src\DeepCarveForCorel\Updates\UpdateVersion.cs;$src\DeepCarveForCorel\Policy\ReleaseNames.cs" />
    <PackageReference Include="Newtonsoft.Json" Version="`$(DcNewtonsoftJsonVersion)" />
    <Reference Include="System.Net.Http" />
    <Reference Include="System.IO.Compression" />
    <Reference Include="System.IO.Compression.FileSystem" />
  </ItemGroup>
</Project>
"@
[IO.File]::WriteAllText((Join-Path $dir 'e2e.csproj'), $proj)
$out = Join-Path $dir 'out'
$ErrorActionPreference = 'Continue'
$build = & 'C:\Program Files\dotnet\dotnet.exe' build (Join-Path $dir 'e2e.csproj') -c Debug -o $out --nologo -v q -clp:NoSummary 2>&1 | Out-String
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0) {
  ($build -split "`r?`n" | Where-Object { $_ -match ': error ' } | Select-Object -Unique) -join "`n"
  throw 'The end-to-end test did not build.'
}
'Flow (fake sign-in, local server, temp folders):'
& (Join-Path $out 'SmallSetupE2E.exe') $Preview $Version
if ($LASTEXITCODE -ne 0) { $bad++ }

# 3. the stamp: only for files that are all there and did not change while the test ran
$after = Get-DcPreviewHashes $Preview $smallSetup
foreach ($k in $before.Keys) {
  if (-not $before[$k]) { "  FAIL  $k is missing, so this preview cannot be published with -FromPreview"; $bad++ }
  elseif ($before[$k] -ne $after[$k]) { "  FAIL  $k changed while the test ran"; $bad++ }
}
if ($bad) { "small setup end to end: FAILED (no tested.json: publish-release.ps1 -FromPreview will refuse this preview)"; exit 1 }
Write-DcStamp $Preview $smallSetup $root $Version $before
$src = Get-DcSource $root
"Stamped $(Join-Path $Preview 'tested.json'): these files, commit $($src.commit)" + $(if ($src.dirty) { ' WITH UNCOMMITTED CHANGES (-FromPreview will refuse it: commit, dry run and test again)' } else { '' })
foreach ($k in $before.Keys) { '  {0,-12} sha256 {1}' -f $k, $before[$k] }
'small setup end to end: OK'
