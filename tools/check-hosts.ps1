# The Trial edition's host pin (owner, 2026-12-12; tools\HostPin.cs does the work):
#   every network address in the Trial add-on, DeepCarve Files (Trial build) and both Trial setups is one of
#     download.deepcarve.design                 every trial, license, update, restore and download call
#     deepcarve.online, api.deepcarve.online    the sign-in and the subscription check only
#     objects.githubusercontent.com, release-assets.githubusercontent.com
#                                               GitHub's signed release-file hosts, ONLY as redirect targets of a link
#                                               download.deepcarve.design gave (TrialSite.IsDownloadHost checks it at run time)
#     display.deepcarve.design                  Add to Display: the Virtual Display's library API, with the shop's key
#     vercel.com, *.blob.vercel-storage.com     Vercel's file storage, where the Virtual Display keeps the shop's .glb files:
#                                               only an upload ticket the Virtual Display gave (DisplayLibrary.UploadTarget)
#     (owner, 2026-12-15: Add to Display is on in the Trial, "make sure the full and trial have the same features apart
#     from licensing"; the beta site stays out of the Trial, Connection\SiteProfile.cs)
#   and nothing names github.com, api.github.com, a HubSpot form host, or deepcarve.design without "download." or
#   "display.".
#   Setup downloads no WebView2 bootstrapper (it only tells the person to install the runtime): none on the list.
# Scans (both fail on anything else):
#   source   the C# files the Trial builds compile (src\Licensing, src\Shared, src\DeepCarveForCorel, src\DeepCarveFiles,
#            src\DeepCarveSetup, src\DeepCarveLicense*, without the two files a Trial build leaves out), comments left
#            out and #if evaluated with the Trial constants (with and without DEEPCARVE_REGISTER_SETUP), every string
#            literal; every text file of the add-on's pages (ui: html, js, css, json, svg, md, txt, licence files;
#            ui\index.html too, the page the docker and DeepCarve Files open, without its change log while that holds
#            only text) and the text setup embeds (src\DeepCarveSetup\Intro, register.txt), outside comments, for
#            scheme://host, //host and bare host names (name.com, .net, .org, .online, .design ...);
#   binary   DeepCarve's OWN compiled code only: the string literals (#US heap) and attribute arguments and constants
#            (#Blob heap) of each assembly given with -Binaries (the compiled Trial builds). It does NOT open embedded
#            resources (their sources are scanned above), the setups' payload (its DeepCarve programs are scanned one
#            by one by make-setup.ps1, its pages above), the third-party DLLs (Newtonsoft.Json, Microsoft WebView2 DLLs
#            and loader) or the signatures. Those carry metadata and licence text that name github.com (Newtonsoft's
#            RepositoryUrl, the Geist font licence), newtonsoft.com, nuget.org, learn/docs/www.microsoft.com and
#            certificate CRL/OCSP hosts; DeepCarve never fetches any of them.
# Not pinned by either scan: a URL that arrives as data at run time. The one such Trial path is a proof's media link
# from the signed-in deepcarve.online account (Proofs\LocalFiles.cs DownloadAsync, https only, any host the account's
# data names). Add to Display's upload ticket also arrives as data, from display.deepcarve.design; the add-on checks it
# at run time (https to vercel.com or *.blob.vercel-storage.com only, or the Virtual Display itself). The testing
# variable DEEPCARVE_DISPLAY_URL (the Virtual Display's local dev server) can point Add to Display at another https
# address or http on this PC, in both editions alike. Every trial, license, update, restore and download call is also pinned at run time (no automatic
# redirects; each link and redirect must pass TrialSite.IsDownloadHost).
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
# the scanner's own check first (ways a host was missed before)
foreach ($s in $pin::SelfTest()) { $problems += "trial host pin: the scanner misses $s" }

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
  # every text file the add-on ships in ui (ui\index.html included: the docker and DeepCarve Files open it), licence
  # files (LICENSE, *.LICENSE.txt, OFL.txt, README-LGPL.txt) listed but not checked
  $text = '.html', '.htm', '.js', '.mjs', '.css', '.json', '.svg', '.md', '.txt', ''
  $pages = @(Get-ChildItem -LiteralPath (Join-Path $root 'ui') -Recurse -File | Where-Object {
      $_.Extension.ToLowerInvariant() -in $text -and $_.FullName -notmatch '\\node_modules\\' } | ForEach-Object { $_.FullName })
  if (-not ($pages | Where-Object { $_.EndsWith('\ui\index.html') })) { $problems += 'trial host pin: ui\index.html was not found to read' }
  elseif ($Report -and -not $pin::ChangeLogSkipped([IO.File]::ReadAllText((Join-Path $root 'ui\index.html')))) { 'note: ui\index.html''s change log holds more than text, so it is scanned too' }
  # the text setup embeds: the animation page and its logo, and the registration marker
  $intro = Join-Path $root 'src\DeepCarveSetup\Intro'
  if (Test-Path -LiteralPath $intro) { $pages += @(Get-ChildItem -LiteralPath $intro -Recurse -File | Where-Object { $_.Extension.ToLowerInvariant() -in $text } | ForEach-Object { $_.FullName }) }
  $marker = Join-Path $root 'src\DeepCarveSetup\register.txt'
  if (Test-Path -LiteralPath $marker) { $pages += $marker }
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
  foreach ($h in $pin::NetworkEndings) { "  *$h" }
  'Limits: the binary scan reads DeepCarve''s own compiled strings, attributes and constants only (not embedded'
  '  resources, third-party DLLs or signatures); a proof media link that comes as deepcarve.online account data is not'
  '  pinned (LocalFiles.DownloadAsync, https only); nor is Add to Display''s upload ticket from display.deepcarve.design'
  '  (checked at run time: https to vercel.com or *.blob.vercel-storage.com only).'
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
