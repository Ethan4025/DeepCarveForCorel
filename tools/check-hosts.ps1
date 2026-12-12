# The Trial edition's host pin (owner, 2026-12-12; tools\HostPin.cs does the work):
#   every network address in the Trial add-on, DeepCarve Files (Trial build) and both Trial setups is one of
#     download.deepcarve.design                 every trial, license, update, restore and download call
#     deepcarve.online, api.deepcarve.online    the sign-in and the subscription check only
#     objects.githubusercontent.com, release-assets.githubusercontent.com
#                                               GitHub's signed release-file hosts, ONLY as redirect targets of a link
#                                               download.deepcarve.design gave (TrialSite.IsDownloadHost checks it at run time)
#   and nothing names github.com, api.github.com, a HubSpot form host, or deepcarve.design without "download.".
#   Setup downloads no WebView2 bootstrapper (it only tells the person to install the runtime): none on the list.
# Scans (both fail on anything else):
#   source   the C# files the Trial builds compile (src\Licensing, src\Shared, src\DeepCarveForCorel, src\DeepCarveFiles,
#            src\DeepCarveSetup, src\DeepCarveLicense*, without the two files a Trial build leaves out), comments left
#            out and #if evaluated with the Trial constants (with and without DEEPCARVE_REGISTER_SETUP), every string
#            literal; the add-on's pages (ui) and setup's animation page (src\DeepCarveSetup\Intro) for scheme://host
#            outside comments;
#   binary   the string literals (#US heap) of each assembly given with -Binaries (the compiled Trial builds).
# Prints problems and "trial host pin FAILED (n)", or "trial host pin OK". -Report also lists every host found and
# where (and the allowed list); -NoSource scans only the binaries (make-setup.ps1 on its built files).
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-hosts.ps1 -Binaries "a.dll|b.exe" [-Report]
param([string]$Binaries = '', [switch]$Report, [switch]$NoSource)
$ErrorActionPreference = 'Stop'
# the compiled files, separated by | (one argument, so it passes through powershell -File)
$bins = @($Binaries -split '\|' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$root = Split-Path -Parent $PSScriptRoot
if (-not ('DeepCarve.Tools.HostPin' -as [type])) {
  Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'HostPin.cs'))) -Language CSharp
}
$pin = [DeepCarve.Tools.HostPin]
$found = New-Object 'System.Collections.Generic.List[DeepCarve.Tools.HostPin+Finding]'
$problems = @()

if (-not $NoSource) {
  $skip = @('src\DeepCarveForCorel\Updates\UpdateKey.cs', 'src\DeepCarveForCorel\Updates\GitHubReleaseSource.cs')
  $cs = @()
  foreach ($top in 'src\Licensing', 'src\Shared', 'src\DeepCarveForCorel', 'src\DeepCarveFiles', 'src\DeepCarveSetup', 'src\DeepCarveLicense', 'src\DeepCarveLicenseHelper') {
    $base = Join-Path $root $top
    if (-not (Test-Path -LiteralPath $base)) { continue }
    $cs += @(Get-ChildItem -LiteralPath $base -Recurse -File -Filter '*.cs' | Where-Object {
        $rel = $_.FullName.Substring($root.Length + 1)
        $rel -notmatch '\\(obj|bin)\\' -and $skip -notcontains $rel } | ForEach-Object { $_.FullName })
  }
  $pages = @(Get-ChildItem -LiteralPath (Join-Path $root 'ui') -Recurse -File | Where-Object {
      $_.Extension -in '.html', '.js', '.css' -and $_.FullName -notmatch '\\node_modules\\' -and $_.FullName.Substring($root.Length + 1) -ne 'ui\index.html' } | ForEach-Object { $_.FullName })
  $intro = Join-Path $root 'src\DeepCarveSetup\Intro'
  if (Test-Path -LiteralPath $intro) { $pages += @(Get-ChildItem -LiteralPath $intro -Recurse -File | Where-Object { $_.Extension -in '.html', '.js', '.css', '.svg' } | ForEach-Object { $_.FullName }) }
  $trial = @('DEEPCARVE_TRIAL', 'DEEPCARVE_NO_UPDATE_KEY', 'DEEPCARVE_PINNED_HOSTS', 'SHOP_SETUP', 'TRACE', 'DEBUG')
  $sets = New-Object 'System.Collections.Generic.List[string[]]'
  $sets.Add([string[]]$trial)
  $sets.Add([string[]]($trial + 'DEEPCARVE_REGISTER_SETUP'))
  if ($cs.Count -lt 100) { $problems += "trial host pin: only $($cs.Count) C# files were found to read" }
  foreach ($f in $pin::ScanSources($root, [string[]]$cs, $sets, [string[]]$pages)) { $found.Add($f) }
}

foreach ($b in $bins) {
  if (-not (Test-Path -LiteralPath $b)) { $problems += "trial host pin: $b was not found"; continue }
  if ($pin::CountStrings($b) -eq 0) { $problems += "trial host pin: no string literals could be read from $b (not a .NET assembly?)"; continue }
  foreach ($f in $pin::ScanBinaries([string[]]@($b))) { $found.Add($f) }
}
if (-not $NoSource -and $bins.Count -eq 0 -and $Report) { 'note: no compiled builds given (-Binaries): the source only' }

foreach ($f in $found) { if ($f.Kind -eq 'PROBLEM') { $problems += "trial host pin: $($f.Where) names $($f.Host): $($f.Why)" } }

if ($Report) {
  'Allowed network hosts (the only ones the Trial builds may talk to):'
  foreach ($h in $pin::Network) { "  $h" }
  'Found, by kind:'
  foreach ($g in ($found | Group-Object Kind | Sort-Object Name)) {
    "  $($g.Name):"
    foreach ($hg in ($g.Group | Group-Object Host | Sort-Object Name)) {
      $where = @($hg.Group | ForEach-Object { $_.Where } | Select-Object -Unique)
      "    $($hg.Name)  ($($where.Count) place(s), e.g. $($where[0]))"
    }
  }
}
if ($problems.Count) { $problems | Select-Object -Unique; "trial host pin FAILED ($(@($problems | Select-Object -Unique).Count))"; exit 1 }
'trial host pin OK'
exit 0
