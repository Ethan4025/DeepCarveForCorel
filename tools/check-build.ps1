# Compiles the add-on's code into a private folder, to check it, without touching src\...\obj or bin
# (several people / agents can run it at once with different -Name values).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-build.ps1 -Name fills
#
# Prints the compiler errors (and warnings with -Warnings), or "check build OK". After a good build it also compiles
# DeepCarve Files and Setup the same way ("DeepCarve Files and Setup build OK") and runs the checks below.
param([string]$Name = 'check', [switch]$Warnings)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$src  = Join-Path $root 'src\DeepCarveForCorel'
$dir  = Join-Path ([IO.Path]::GetTempPath()) ("deepcarve-check-" + $Name)
New-Item -ItemType Directory -Force $dir | Out-Null
$proj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="$root\src\Directory.Build.props" />
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <UseWPF>true</UseWPF>
    <AssemblyName>DeepCarve</AssemblyName>
    <RootNamespace>DeepCarve.Corel</RootNamespace>
    <PlatformTarget>x64</PlatformTarget>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <GenerateAssemblyInfo>true</GenerateAssemblyInfo>
    <SatelliteResourceLanguages>en</SatelliteResourceLanguages>
    <NoWarn>CS1591</NoWarn>
    <DefaultItemExcludes>`$(DefaultItemExcludes);files\**;setup\**</DefaultItemExcludes>
  </PropertyGroup>
  <ItemGroup>
    <!-- as in DeepCarveForCorel.csproj: DeepCarve Files uses some of the add-on's internal classes (checked below) -->
    <AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleTo">
      <_Parameter1>DeepCarveFiles</_Parameter1>
    </AssemblyAttribute>
    <Compile Include="$src\**\*.cs" Exclude="$src\obj\**;$src\bin\**" />
    <Compile Include="$root\src\Shared\*.cs" />
    <!-- the Trial edition only (-p:DeepCarveEdition=Trial, tools\check-license.ps1 builds a copy of this project so):
         the trial gate's sources, so Policy\TrialPolicy.cs is checked (docs\Trial-Merge.md). A Full build has none. -->
    <Compile Include="$root\src\Licensing\**\*.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <!-- the Trial edition carries no GitHub key (2026-12-12): as DeepCarveForCorel.csproj, no key-reading code in it -->
    <Compile Remove="$src\Updates\UpdateKey.cs;$src\Updates\GitHubReleaseSource.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Reference Include="System.Security" />
    <PackageReference Include="Microsoft.Web.WebView2" Version="`$(DcWebView2Version)" />
    <PackageReference Include="Newtonsoft.Json" Version="`$(DcNewtonsoftJsonVersion)" />
    <Reference Include="System.Net.Http" />
    <Reference Include="Microsoft.CSharp" />
    <Reference Include="System.IO.Compression" />
    <Reference Include="System.IO.Compression.FileSystem" />
    <Reference Include="Corel.Interop.VGCore">
      <HintPath>C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64\Assemblies\Corel.Interop.VGCore.dll</HintPath>
      <Private>false</Private>
      <EmbedInteropTypes>true</EmbedInteropTypes>
    </Reference>
  </ItemGroup>
</Project>
"@
[IO.File]::WriteAllText((Join-Path $dir 'check.csproj'), $proj)
$out = & 'C:\Program Files\dotnet\dotnet.exe' build (Join-Path $dir 'check.csproj') -c Debug --nologo -v q -clp:NoSummary 2>&1 | Out-String
$lines = $out -split "`r?`n" | Where-Object { $_ -match ': error ' -or ($Warnings -and $_ -match ': warning ') } |
  ForEach-Object { ($_ -replace [regex]::Escape($src + '\'), '') -replace '\s*\[[^\]]*check\.csproj\]$', '' } | Select-Object -Unique
# After a good build, the geometry self-tests run in a separate PowerShell process, so the DLL in $dir stays unlocked.
# Some of the classes are internal, so the script calls them through reflection. A problem is printed; it never fails the check.
$selfTest = @'
param([string]$Dll, [string]$Src, [string]$Root, [string]$Dir)
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::LoadFrom($Dll)
$bad = 0
foreach ($n in 'PiecesGeometry','PieceRoles','BandGeometrySelfTest','BandModelSelfTest','BandWindowSelfTest','BandRingSelfTest','ShapesIso','ShapesLine','ShopSetup','SubscriptionSelfTest','PictureSelfTest','FinishShades','EngravingTypes','OrderLayoutSelfTest','WindowSelfTest','FaceLinksSelfTest','SbGranitesSelfTest','FinishPicturesSelfTest','SbQuoteSelfTest','LengthText','InscriptionSelfTest','Proof3DSelfTest','Proof3DStepsSelfTest','PricingSelfTest','OrderWatchSelfTest','OrderChangeSelfTest','MonuCadSelfTest','DateTextSelfTest','LetteringStyleSelfTest','UpdateSelfTest','LibrarySelfTest','EmblemSelfTest','SbProjectSelfTest','WebServeSelfTest','WindowFitSelfTest','CrashGuardSelfTest','FaceVectorSelfTest','StageTabsSelfTest','SetupFlowSelfTest','LicensePolicySelfTest','CompanySyncSelfTest','DisplayLibrarySelfTest','TagSearchSelfTest','OnlineLibrarySelfTest','DesignLibrarySelfTest','ShapeCarveSelfTest') {
  try {
    $t = $asm.GetType('DeepCarve.Corel.Tools.' + $n, $true)
    $m = $t.GetMethod('SelfTest', [Reflection.BindingFlags]'Public,NonPublic,Static', $null, [Type[]]@(), $null)
    $fails = @($m.Invoke($null, @()))
    if ($fails.Count -gt 0) { $bad++; $fails | ForEach-Object { "self-test $n FAILED: $_" } }
  } catch { $bad++; "self-test $n not run: " + $(if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message }) }
}
if ($bad) { "self-tests: $bad with problems" } else { 'self-tests OK' }

# DeepCarve window file checks (build plan 7.2; print only, never fail). Here, in the same process as the self-tests, so
# looking up the hosted classes does not lock the DLL of the build.
try {
  $appText = Get-Content (Join-Path $Src 'Addon\AppUI.xslt') -Raw
  $usrText = Get-Content (Join-Path $Src 'Addon\UserUI.xslt') -Raw
  [void][xml]$appText; [void][xml]$usrText
  # the DeepCarve window floats on its own (2026-12-07, Docker\WindowFloat.cs): no docker of it, and its two entries go through the add-on
  if ($appText -match '<dockerData guid="0d2ce4a1-6397-4478-ae11-28ffb30b99b1"') { 'window check: AppUI.xslt still declares the old DeepCarve window docker (the window must only float)' }
  if ($appText -match '<itemData guid="f6e2b6b0-a3bc-487d-8a3e-e3fbefdfa9d5"') { 'window check: AppUI.xslt still declares the old DeepCarve window docker''s hosted control' }
  foreach ($i in 'dde56d14-1179-499c-aaa8-72564f297c9c', '207edabc-a32e-4c6c-ab8b-3c127afd60ff') {
    if ($appText -notmatch ('<itemData guid="' + $i + '"[^>]*?check="\*Bind\(DataSource=DeepCarveMenuDS;Path=WindowShown\)"\s+onInvoke="\*Bind\(DataSource=DeepCarveMenuDS;Path=Window\)"')) { "window check: entry $i does not show the floating DeepCarve window (DeepCarveMenuDS Window / WindowShown)" }
  }
  $ms = $asm.GetType('DeepCarve.Corel.Workspace.DeepCarveMenuSource', $true)
  if (-not $ms.GetMethod('Window', [Type[]]@()) -or -not $ms.GetProperty('WindowShown')) { 'window check: DeepCarveMenuSource has no Window() or WindowShown' }
  if (-not $asm.GetType('DeepCarve.Corel.WindowFloat')) { 'window check: the floating window class DeepCarve.Corel.WindowFloat is missing' }
  if ($appText -notmatch 'dockerData guid="e6ab395f-e56f-403b-a33b-770406ce73fb"\s+userCaption="DeepCarve Orders"') { 'window check: the main docker is not captioned "DeepCarve Orders"' }
  if ($usrText -notmatch 'dde56d14-1179-499c-aaa8-72564f297c9c') { 'window check: Window > Dockers has no DeepCarve window entry (UserUI.xslt)' }
  if ((Get-Content (Join-Path $Root 'tools\make-workspace.ps1') -Raw) -notmatch 'dde56d14-1179-499c-aaa8-72564f297c9c') { 'window check: make-workspace.ps1 $dockerItems has no DeepCarve window entry' }
  $guids = [regex]::Matches($appText, 'guid="([0-9a-f-]{36})"') | ForEach-Object { $_.Groups[1].Value }
  $dupes = $guids | Group-Object | Where-Object Count -gt 1
  if ($dupes) { 'window check: GUIDs used twice in AppUI.xslt: ' + (($dupes | ForEach-Object Name) -join ', ') }
  foreach ($m in [regex]::Matches($appText, 'hostedType="[^,]+,([^"]+)"')) { if (-not $asm.GetType($m.Groups[1].Value)) { 'window check: hostedType class not found: ' + $m.Groups[1].Value } }
  $hits = Get-ChildItem (Join-Path $Root 'ui') -Recurse -Include *.js,*.html,*.md | Select-String -Pattern 'selection window' -SimpleMatch
  foreach ($hit in $hits) { 'window check: "selection window" in ' + $hit.Path + ':' + $hit.LineNumber }
} catch { 'window check not run: ' + $_.Exception.Message }

# Tool groups and dockers (T6; print only, never fail). Every group in ToolCatalog.Groups has its DeepCarve menu entry
# (AppUI.xslt itemData, listed in the DeepCarve menu), its menu method (DeepCarveMenuSource) and its toolbar glyph and
# tip (ToolsToolbarHost.GroupGlyph / GroupTip). The Window > Dockers entries (UserUI.xslt, make-workspace.ps1
# $dockerItems) are the same list, each shows a docker AppUI.xslt declares, and every docker class's guid is one of them.
try {
  $groups = @($asm.GetType('DeepCarve.Corel.Tools.ToolCatalog', $true).GetField('Groups').GetValue($null))
  $dcMenu = [regex]::Match($appText, '(?s)<commandBarData guid="2c9cb03a-2aa6-4011-8dcc-8ce7592eaef8".*?</commandBarData>').Value
  $menuSource = $asm.GetType('DeepCarve.Corel.Workspace.DeepCarveMenuSource', $true)
  $barText = Get-Content (Join-Path $Src 'Workspace\ToolsToolbarHost.cs') -Raw
  $tipBody = [regex]::Match($barText, '(?s)string GroupTip\(.*?default:').Value
  $glyphBody = [regex]::Match($barText, '(?s)string\[\] GroupGlyph\(.*?default:').Value
  foreach ($g in $groups) {
    $q = [regex]::Escape($g)
    $item = [regex]::Match($appText, '<itemData guid="([0-9a-f-]{36})"[^>]*?userCaption="' + $q + '" onInvoke="\*Bind\(DataSource=DeepCarveMenuDS;Path=' + $q + '\)"')
    if (-not $item.Success) { "group check: $g has no DeepCarve menu entry in AppUI.xslt" }
    elseif ($dcMenu -notmatch ('guidRef="' + $item.Groups[1].Value + '"')) { "group check: $g is not in the DeepCarve menu (AppUI.xslt)" }
    if (-not $menuSource.GetMethod($g, [Type[]]@())) { "group check: $g has no DeepCarveMenuSource.$g() (Workspace\DeepCarveMenu.cs)" }
    if ($tipBody -notmatch ('case "' + $q + '":')) { "group check: $g has no toolbar tip (ToolsToolbarHost.GroupTip)" }
    if ($glyphBody -notmatch ('case "' + $q + '":')) { "group check: $g has no toolbar glyph (ToolsToolbarHost.GroupGlyph)" }
  }
  $dockers = @([regex]::Matches($appText, '<dockerData guid="([0-9a-f-]{36})"') | ForEach-Object { $_.Groups[1].Value })
  $usrDockers = [regex]::Match($usrText, "(?s)commandBarData\[@guid='3eaa9bbe-28fd-4672-9128-02974ee96332'\]/menu"">.*?</xsl:template>").Value
  $userItems = @([regex]::Matches($usrDockers, "item\[@guidRef='([0-9a-f-]{36})'\]") | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
  if (-not $userItems.Count) { 'docker check: no Window > Dockers entries found in UserUI.xslt' }
  $wsList = [regex]::Match((Get-Content (Join-Path $Root 'tools\make-workspace.ps1') -Raw), '\$dockerItems = @\(([^)]*)\)').Groups[1].Value
  $wsItems = @([regex]::Matches($wsList, '[0-9a-f-]{36}') | ForEach-Object { $_.Value })
  $diff = @(Compare-Object $userItems $wsItems | ForEach-Object { $_.InputObject })
  if ($diff.Count) { 'docker check: UserUI.xslt and make-workspace.ps1 $dockerItems differ: ' + ($diff -join ', ') }
  $shown = @()
  foreach ($i in $userItems) {
    $m = [regex]::Match($appText, '<itemData guid="' + $i + '"[^>]*?check="\*Docker\(''([0-9a-f-]{36})''\)"')
    # the floating DeepCarve window (not a docker since 2026-12-07): shown and hidden through the add-on
    if (-not $m.Success -and $appText -match ('<itemData guid="' + $i + '"[^>]*?check="\*Bind\(DataSource=DeepCarveMenuDS;Path=WindowShown\)"')) { continue }
    if (-not $m.Success) { "docker check: Window > Dockers entry $i is not a docker button in AppUI.xslt"; continue }
    $shown += $m.Groups[1].Value
    if ($dockers -notcontains $m.Groups[1].Value) { "docker check: Window > Dockers entry $i shows docker $($m.Groups[1].Value), which AppUI.xslt does not declare" }
  }
  foreach ($d in $dockers) { if ($shown -notcontains $d) { "docker check: docker $d has no Window > Dockers entry" } }
  $flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
  $oldWin = $asm.GetType('DeepCarve.Corel.WindowDocker', $true).GetField('OldDockerGuid', [Reflection.BindingFlags]'Public,NonPublic,Static')
  if ($oldWin -and $dockers -contains [string]$oldWin.GetRawConstantValue()) { 'docker check: the DeepCarve window''s old docker is declared again in AppUI.xslt (it must only float)' }
  foreach ($c in @(@('DeepCarve.Corel.Workspace.DeepCarveCommands', 'DockerGuid'), @('DeepCarve.Corel.WindowDocker', 'OrdersDockerGuid'),
                   @('DeepCarve.Corel.Tools.ToolsDocker', 'DockerGuid'),
                   @('DeepCarve.Corel.ShapeBuilder.ShapeBuilderDocker', 'DockerGuid'), @('DeepCarve.Corel.SettingsDocker', 'DockerGuid'),
                   @('DeepCarve.Corel.Proof3D.Proof3DDocker', 'DockerGuid'), @('DeepCarve.Corel.Pricing.PricingDocker', 'DockerGuid'),
                   @('DeepCarve.Corel.Tools.BandDocker', 'DockerGuid'))) {
    $f = $asm.GetType($c[0], $true).GetField($c[1], $flags)
    if (-not $f) { "docker check: $($c[0]).$($c[1]) not found"; continue }
    $v = [string]$f.GetRawConstantValue()
    if ($dockers -notcontains $v) { "docker check: $($c[0]).$($c[1]) ($v) is not a docker in AppUI.xslt" }
  }
} catch { 'group check not run: ' + $_.Exception.Message }

# The DeepCarve window's names as the host knows them (W12): the page check below compares ui\window\views with them.
try {
  $contract = $asm.GetType('DeepCarve.Corel.Tools.WindowContract', $true)
  $kinds = $asm.GetType('DeepCarve.Corel.Tools.WindowKinds', $true)
  $flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
  $tabs = @{}
  foreach ($k in $kinds.GetField('All', $flags).GetValue($null)) { $tabs[$k] = @($kinds.GetMethod('Tabs', $flags).Invoke($null, @($k))) }
  $names = @{ fields = @($contract.GetField('PageFields', $flags).GetValue($null)); tabs = $tabs }
  [IO.File]::WriteAllText((Join-Path $Dir 'window-names.json'), (ConvertTo-Json $names -Depth 4 -Compress))
} catch { 'window names not written: ' + $_.Exception.Message }

# Shape Builder record ids (S10): SbStore.SafeId on sample names (an empty answer where it refuses the name), for the
# id check below to compare with the page's safeId (ui\shapebuilder\sb-app.js).
try {
  $store = $asm.GetType('DeepCarve.Corel.ShapeBuilder.SbStore', $true).GetMethod('SafeId', [Reflection.BindingFlags]'Public,NonPublic,Static')
  $samples = @('granite_georgia-grey', 'hide_shape_top:oval', 'item_tablet', 'member_corner-scotia-x1y2', 'color_cat-s-eye-brown',
    '  two  words  ', '--a__b--', ('a' * 120), ('ab-' * 40), '---', '', ('x' + [char]0xE9 + 'y'), ([string][char]0xFEFF + 'z' + [char]0xA0),
    ('tab' + [char]9 + 'name'), ('z' + [char]0xD83D + [char]0xDE00 + 'q'), 'Rose 2" x 4"')
  $ids = foreach ($s in $samples) {
    try { [pscustomobject]@{ name = $s; id = [string]$store.Invoke($null, @(,$s)) } } catch { [pscustomobject]@{ name = $s; id = '' } }
  }
  [IO.File]::WriteAllText((Join-Path $Dir 'sb-ids.json'), (ConvertTo-Json -InputObject @($ids) -Compress))
} catch { 'shape builder ids not written: ' + $_.Exception.Message }
'@
function Invoke-SelfTests {
  $script = Join-Path $dir 'selftest.ps1'
  [IO.File]::WriteAllText($script, $selfTest)
  foreach ($f in 'window-names.json', 'sb-ids.json') { $p = Join-Path $dir $f; if (Test-Path $p) { Remove-Item $p -Force } }
  & powershell -NoProfile -ExecutionPolicy Bypass -File $script -Dll (Join-Path $dir 'bin\Debug\net48\DeepCarve.dll') -Src $src -Root $root -Dir $dir
}

# E9: DeepCarve Files and Setup, compiled the same way in private folders ($dir\files, $dir\setup), so a change to the
# add-on's internal classes or to src\Shared (ShopSetupFile.cs and the four ShopSetup*.cs beside it feed Setup, OrderLayout.cs feeds DeepCarve Files) is
# caught here too. DeepCarve Files is compiled against the DeepCarve.dll built above (DeepCarveFiles.csproj has a
# ProjectReference instead). Setup is compiled without payload.zip and without the small setup's built-in DLLs and key (they are only read when setup runs). Keep these two in
# step with src\DeepCarveFiles\DeepCarveFiles.csproj and src\DeepCarveSetup\DeepCarveSetup.csproj. Prints the errors, or
# "DeepCarve Files and Setup build OK".
$filesProj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="$root\src\Directory.Build.props" />
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net48</TargetFramework>
    <UseWPF>true</UseWPF>
    <AssemblyName>DeepCarveFiles</AssemblyName>
    <RootNamespace>DeepCarve.Files</RootNamespace>
    <PlatformTarget>x64</PlatformTarget>
    <StartupObject>DeepCarve.Files.Program</StartupObject>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <GenerateAssemblyInfo>true</GenerateAssemblyInfo>
    <SatelliteResourceLanguages>en</SatelliteResourceLanguages>
    <!-- CS0436: OrderLayout.cs is compiled into the DeepCarve.dll above too (src\Shared\*.cs, for its self-test) -->
    <NoWarn>CS1591;CS0436</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$root\src\DeepCarveFiles\**\*.cs" Exclude="$root\src\DeepCarveFiles\obj\**;$root\src\DeepCarveFiles\bin\**" />
    <Compile Include="$root\src\Shared\OrderLayout.cs" />
    <PackageReference Include="Microsoft.Web.WebView2" Version="`$(DcWebView2Version)" />
    <PackageReference Include="Newtonsoft.Json" Version="`$(DcNewtonsoftJsonVersion)" />
    <Reference Include="DeepCarve">
      <HintPath>$dir\bin\Debug\net48\DeepCarve.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="System.Windows.Forms" />
    <Reference Include="System.Net.Http" />
  </ItemGroup>
</Project>
"@
$setupProj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="$root\src\Directory.Build.props" />
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net48</TargetFramework>
    <UseWindowsForms>true</UseWindowsForms>
    <AssemblyName>DeepCarveSetup</AssemblyName>
    <RootNamespace>DeepCarve.Setup</RootNamespace>
    <PlatformTarget>x64</PlatformTarget>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <GenerateAssemblyInfo>true</GenerateAssemblyInfo>
    <SatelliteResourceLanguages>en</SatelliteResourceLanguages>
    <NoWarn>CS1591</NoWarn>
  </PropertyGroup>
  <PropertyGroup Condition="Exists('$root\src\Shared\ShopSetupFile.cs')">
    <DefineConstants>`$(DefineConstants);SHOP_SETUP</DefineConstants>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$root\src\DeepCarveSetup\**\*.cs" Exclude="$root\src\DeepCarveSetup\obj\**;$root\src\DeepCarveSetup\bin\**" />
    <Compile Include="$root\src\Shared\ShopSetupFile.cs" Condition="Exists('$root\src\Shared\ShopSetupFile.cs')" />
    <Compile Include="$root\src\Shared\ShopSetupTypes.cs" Condition="Exists('$root\src\Shared\ShopSetupFile.cs')" />
    <Compile Include="$root\src\Shared\ShopSetupFileStore.cs" Condition="Exists('$root\src\Shared\ShopSetupFile.cs')" />
    <Compile Include="$root\src\Shared\ShopSetupApply.cs" Condition="Exists('$root\src\Shared\ShopSetupFile.cs')" />
    <Compile Include="$root\src\Shared\ShopSetupSelfTest.cs" Condition="Exists('$root\src\Shared\ShopSetupFile.cs')" />
    <!-- setup's update mode (/waitpid /quiet /log, owner 2026-12-09), shared with the add-on -->
    <Compile Include="$root\src\Shared\UpdateArgs.cs" />
    <!-- the small setup (2026-12-10): the install steps, the sign-in check, the checked download and the add-on's update source -->
    <Compile Include="$root\src\Shared\SetupPayload.cs" />
    <Compile Include="$root\src\Shared\SetupFlow.cs" />
    <Compile Include="$root\src\Shared\SessionCheck.cs" />
    <Compile Include="$root\src\Shared\VerifiedDownload.cs" />
    <Compile Include="$root\src\Shared\LinkReleaseSource.cs" />
    <Compile Include="$root\src\Shared\AddonFolderAccess.cs" />
    <Compile Remove="$root\src\DeepCarveSetup\TrialFolderAccess.cs" Condition="'`$(DeepCarveEdition)' != 'Trial'" />
    <!-- the Trial setup only: the phone check and the trial key (as src\DeepCarveSetup\DeepCarveSetup.csproj) -->
    <Compile Include="$root\src\Licensing\TrialStart.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\TrialStore.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\TrialClient.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\TrialKey.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\TrialPublicKey.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\SignedAnswer.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\MachineId.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\DiskSerial.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\RestoreConfig.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\Licensing\LicenseWords.cs" Condition="'`$(DeepCarveEdition)' == 'Trial'" />
    <Compile Include="$root\src\DeepCarveForCorel\Updates\IUpdateSource.cs" />
    <Compile Include="$root\src\DeepCarveForCorel\Updates\GitHubReleaseSource.cs" Condition="'`$(DeepCarveEdition)' != 'Trial'" />
    <Compile Include="$root\src\DeepCarveForCorel\Updates\ReleaseInfo.cs" />
    <Compile Include="$root\src\DeepCarveForCorel\Policy\ReleaseNames.cs" />
    <Compile Include="$root\src\DeepCarveForCorel\Updates\UpdateKey.cs" Condition="'`$(DeepCarveEdition)' != 'Trial'" />
    <Compile Include="$root\src\DeepCarveForCorel\Updates\UpdateVersion.cs" />
    <Reference Include="System.IO.Compression" />
    <Reference Include="System.IO.Compression.FileSystem" />
    <Reference Include="System.Net.Http" />
    <PackageReference Include="Newtonsoft.Json" Version="`$(DcNewtonsoftJsonVersion)" ExcludeAssets="runtime" />
    <PackageReference Include="Microsoft.Web.WebView2" Version="`$(DcWebView2Version)" ExcludeAssets="runtime;native" />
    <Reference Include="Microsoft.CSharp" />
  </ItemGroup>
</Project>
"@
function Invoke-OtherBuilds {
  $ErrorActionPreference = 'Continue'
  $errors = @()
  foreach ($p in @(@('files', $filesProj), @('setup', $setupProj))) {
    $pd = Join-Path $dir $p[0]
    New-Item -ItemType Directory -Force $pd | Out-Null
    $pf = Join-Path $pd ($p[0] + '.csproj')
    [IO.File]::WriteAllText($pf, $p[1])
    $o = & 'C:\Program Files\dotnet\dotnet.exe' build $pf -c Debug --nologo -v q -clp:NoSummary 2>&1 | Out-String
    $code = $LASTEXITCODE
    $e = @($o -split "`r?`n" | Where-Object { $_ -match ': error ' -or ($Warnings -and $_ -match ': warning ') } |
      ForEach-Object { ($_ -replace [regex]::Escape($root + '\src\'), '') -replace '\s*\[[^\]]*\.csproj\]$', '' } | Select-Object -Unique)
    if ($code -and -not ($e | Where-Object { $_ -match ': error ' })) { $e += "$($p[0]).csproj: error : the build failed with no compiler error (exit $code)" }
    $errors += $e
  }
  $n = @($errors | Where-Object { $_ -match ': error ' }).Count
  $errors
  if ($n) { "DeepCarve Files and Setup build FAILED ($n errors)" } else { 'DeepCarve Files and Setup build OK' }
}

# W12: the field names ui\window\views\*.js send and each view's tabs, against WindowContract.PageFields and
# WindowKinds.Tabs (window-names.json, written by the self-test step). Runs the view scripts in node with a stand-in WIN.
$pageNames = @'
const fs = require('fs'), path = require('path'), vm = require('vm');
const [ui, namesFile] = process.argv.slice(2);
const host = JSON.parse(fs.readFileSync(namesFile, 'utf8'));
const list = x => x == null ? [] : [].concat(x);
const fields = list(host.fields);
const groups = new Set(fields.map(f => f.split('.')[0]));
const views = path.join(ui, 'views');
const files = fs.readdirSync(views).filter(f => f.endsWith('.js')).sort();
const seen = new Set();
for (const f of files) {
  const text = fs.readFileSync(path.join(views, f), 'utf8');
  for (const m of text.matchAll(/'([a-z]+)\.([A-Za-z]+(?:\.[A-Za-z]+)?)'/g)) if (groups.has(m[1])) seen.add(m[1] + '.' + m[2]);
}
for (const f of seen) if (!fields.includes(f)) console.log('window page: the page sends ' + f + ', which is not in WindowContract.PageFields');
for (const f of fields) if (!seen.has(f)) console.log('window page: WindowContract.PageFields has ' + f + ', which no view sends');
const WIN = { h: () => null, svg: () => null, views: {} };
const ctx = vm.createContext({ WIN, console, document: { addEventListener() {}, querySelector() { return null; } } });
let ran = true;
for (const f of files) {
  try { vm.runInContext(fs.readFileSync(path.join(views, f), 'utf8'), ctx, { filename: f }); }
  catch (e) { ran = false; console.log('window page: tabs not compared (' + f + ': ' + e.message + ')'); }
}
if (ran) {
  const kinds = new Set(Object.keys(WIN.views).concat(Object.keys(host.tabs || {})));
  for (const k of kinds) {
    const page = (WIN.views[k] && WIN.views[k].tabs || []).map(t => t.id).join(', ');
    const want = list((host.tabs || {})[k]).join(', ');
    if (page !== want) console.log('window page: the ' + k + ' tabs are "' + page + '" on the page but "' + want + '" in WindowKinds.Tabs');
  }
}
'@

# The Settings docker's layout (ui\settings-layout.js, round 11 cleanup 2026-12-08): every tab and group has a name, no
# setting is named twice, every alias and "tab:" link goes to a tab or group that exists, the round 11 settings have a
# place of their own (not "More settings"), and the Settings page has no "…" character. Prints problems only, so a good
# layout leaves "window page OK" as it is.
$settingsLayout = @'
const fs = require('fs'), path = require('path'), vm = require('vm');
const ui = process.argv[2], out = [];
const say = t => out.push('settings layout: ' + t);
try {
  const ctx = vm.createContext({ window: {} });
  vm.runInContext(fs.readFileSync(path.join(ui, 'settings-layout.js'), 'utf8'), ctx, { filename: 'settings-layout.js' });
  const NS = ctx.window.DCSettings || {};
  const ids = {}, named = {}, tabs = {};
  (NS.LAYOUT || []).forEach(t => {
    if (!t.id || !t.name || !t.title) say('a tab has no id, name or title');
    if (tabs[t.id]) say('tab ' + t.id + ' twice'); tabs[t.id] = 1; ids[t.id] = 1;
    (t.groups || []).forEach(g => {
      if (!g.id || !g.title) say('a group on ' + t.id + ' has no id or title');
      if (ids[t.id + '/' + g.id]) say('group ' + t.id + '/' + g.id + ' twice'); ids[t.id + '/' + g.id] = 1;
      (g.rows || []).forEach(r => {
        const keys = typeof r === 'string' ? [r] : r.key ? [r.key] : r.pair ? r.pair : [];
        keys.forEach(k => { if (named[k]) say(k + ' is named twice (' + named[k] + ' and ' + t.id + '/' + g.id + ')'); named[k] = t.id + '/' + g.id; });
      });
    });
  });
  if (!Object.keys(tabs).length) say('no tabs');
  NS.LAYOUT.forEach(t => t.groups.forEach(g => g.rows.forEach(r => {
    if (r && typeof r.act === 'string' && r.act.indexOf('tab:') === 0 && !ids[r.act.slice(4)]) say('link ' + r.act + ' goes nowhere');
  })));
  // a catch-all ({ prefix }) takes its settings in layout order: an earlier, shorter one must leave a later one's keys (except)
  const seen = [];
  NS.LAYOUT.forEach(t => t.groups.forEach(g => g.rows.forEach(r => {
    if (!r || typeof r.prefix !== 'string') return;
    seen.forEach(p => { if (r.prefix.indexOf(p.prefix) === 0 && !(p.except && r.prefix.indexOf(p.except) === 0))
      say('catch-all ' + r.prefix + ' (' + t.id + '/' + g.id + ') gets nothing: ' + p.prefix + ' (' + p.at + ') takes it first'); });
    seen.push({ prefix: r.prefix, except: r.except, at: t.id + '/' + g.id });
  })));
  Object.keys(NS.ALIAS || {}).forEach(a => { if (!ids[NS.ALIAS[a]]) say('alias ' + a + ' goes to ' + NS.ALIAS[a] + ', which is not there'); });
  Object.keys(NS.SECTION_TAB || {}).forEach(s => { if (!tabs[NS.SECTION_TAB[s]]) say('section ' + s + ' goes to tab ' + NS.SECTION_TAB[s] + ', which is not there'); });
  ['window.page-presets', 'lettering.limit-family', 'lettering.limit-names', 'lettering.limit-epitaph', 'lettering.role-date-format',
   'shapebuilder.quote-art-markers', 'shapebuilder.quote-svc-sandblast', 'shapebuilder.quote-svc-etch-corner', 'shapebuilder.quote-svc-etch-scene-small',
   'shapebuilder.quote-svc-etch-scene-large', 'shapebuilder.quote-etch-scene-limit', 'shapebuilder.quote-svc-etch-custom']
    .forEach(k => { if (!named[k]) say(k + ' has no place of its own (it would be under More settings)'); });
} catch (e) { say('not checked: ' + e.message); }
for (const f of ['settings.html', 'settings.js', 'settings-layout.js', 'settings-ebc.js', 'settings-shop-setup.js']) {
  try { if (fs.readFileSync(path.join(ui, f), 'utf8').indexOf('\u2026') >= 0) say(f + ' has a "\u2026" character (write ... or a full stop)'); } catch (e) { say(f + ' not read'); }
}
if (out.length) console.log(out.join('\n'));
'@

# DeepCarve window page (ui\window): script syntax, then the field and tab names against the host's ($pageNames), with
# node when it is installed (print only, never fails the check)
function Invoke-PageCheck {
  # node's error output must not stop the script ('Stop' turns it into a NativeCommandError in Windows PowerShell)
  $ErrorActionPreference = 'Continue'
  $node = Get-Command node -ErrorAction SilentlyContinue
  if (-not $node) { 'window page: not checked (node is not installed)'; return }
  $ui = Join-Path $root 'ui\window'
  if (-not (Test-Path $ui)) { 'window page: not checked (no ui\window folder)'; return }
  $bad = @(Get-ChildItem $ui -Recurse -Filter *.js | ForEach-Object {
    $o = @(& $node.Source --check $_.FullName 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE) { $_.FullName.Substring($root.Length + 1) + ': ' + (($o | Where-Object { $_ -match '\w*Error:' } | Select-Object -First 1)) }
  })
  $names = Join-Path $dir 'window-names.json'
  $odd = @()
  if (-not (Test-Path $names)) { $odd += 'window page: names not compared (the self-test step wrote no window-names.json)' }
  elseif (-not $bad.Count) {
    $script = Join-Path $dir 'pagenames.js'
    [IO.File]::WriteAllText($script, $pageNames)
    $odd = @(& $node.Source $script $ui $names 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ })
    if ($LASTEXITCODE) { $odd = @('window page: names not compared: ' + ($odd | Select-Object -First 1)) }
  }
  # the one rule for typed sizes (owner Q4 / B36): ui\common\length.js runs the same examples as Tools\LengthText.cs
  $lenJs = Join-Path $root 'ui\common\length.js'
  if (-not (Test-Path $lenJs)) { $odd += 'window page: ui\common\length.js is missing' }
  else {
    $lenOut = @(& $node.Source -e "require(process.argv[1]); console.log(globalThis.DCLength.selfTest().map(x => 'length rule (ui\\common\\length.js): ' + x).join('\n'))" $lenJs 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ })
    if ($LASTEXITCODE) { $odd += 'window page: length rule not checked: ' + ($lenOut | Select-Object -First 1) } else { $odd += $lenOut }
  }
  # the Settings docker's layout ($settingsLayout above; problems only)
  $slScript = Join-Path $dir 'settingslayout.js'
  [IO.File]::WriteAllText($slScript, $settingsLayout)
  $slOut = @(& $node.Source $slScript (Join-Path $root 'ui') 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ })
  if ($LASTEXITCODE) { $odd += 'settings layout: not checked: ' + ($slOut | Select-Object -First 1) } else { $odd += $slOut }
  if ($bad.Count) { $bad | ForEach-Object { 'window page: syntax problem in ' + $_ } }
  elseif ($odd.Count) { $odd }
  else { 'window page OK' }
}

# S10: the Shape Builder page's safeId (sb-app.js) must name a record the way SbStore.SafeId does, or the page looks for a
# file under another name than the add-on saved it. Compares the two on the names in sb-ids.json (written by the self-test
# step). Print only, never fails the check.
$sbIds = @'
const fs = require('fs');
const [app, file] = process.argv.slice(2);
const m = fs.readFileSync(app, 'utf8').match(/^const safeId=(.*);\s*$/m);
if (!m) { console.log('shape builder ids: no safeId found in sb-app.js'); process.exit(0); }
const safeId = eval('(' + m[1] + ')');
let bad = 0;
for (const x of [].concat(JSON.parse(fs.readFileSync(file, 'utf8')))) {
  const js = safeId(x.name);
  if (js !== x.id) { bad++; console.log('shape builder ids: ' + JSON.stringify(x.name) + ' is ' + JSON.stringify(js) + ' in sb-app.js safeId but ' + JSON.stringify(x.id) + ' in SbStore.SafeId'); }
}
if (!bad) console.log('shape builder ids OK');
'@
function Invoke-ShapeBuilderIdCheck {
  $ErrorActionPreference = 'Continue'
  $node = Get-Command node -ErrorAction SilentlyContinue
  if (-not $node) { 'shape builder ids: not checked (node is not installed)'; return }
  $ids = Join-Path $dir 'sb-ids.json'
  if (-not (Test-Path $ids)) { 'shape builder ids: not compared (the self-test step wrote no sb-ids.json)'; return }
  $script = Join-Path $dir 'sbids.js'
  [IO.File]::WriteAllText($script, $sbIds)
  $o = @(& $node.Source $script (Join-Path $root 'ui\shapebuilder\sb-app.js') $ids 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ })
  if ($LASTEXITCODE) { 'shape builder ids: not compared: ' + ($o | Select-Object -First 1) } else { $o }
  # round 14 (assemblies, owner 2026-12-08): the placement of an assembly's pieces (ui\shapebuilder\sb-place.js) and its
  # node self-test (sb-selftest.js, which prints problems only). Only problems are printed, so the OK lines stay seven.
  $sb = Join-Path $root 'ui\shapebuilder'
  $place = Join-Path $sb 'sb-place.js'
  if (Test-Path $place) {
    $c = @(& $node.Source --check $place 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE) { 'shape builder: syntax problem in sb-place.js: ' + (($c | Where-Object { $_ -match '\w*Error:' } | Select-Object -First 1)) }
    else {
      $test = Join-Path $sb 'sb-selftest.js'
      if (Test-Path $test) {
        $t = @(& $node.Source $test 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ })
        if ($LASTEXITCODE -and -not $t.Count) { 'shape builder self-test: did not run' }
        $t | ForEach-Object { 'shape builder self-test: ' + $_ }
      } else { 'shape builder self-test: sb-selftest.js is missing' }
    }
  }
}

# The 3D Proof page (2026-12-07): script syntax of ui\proof3d, then ui\proof3d\p3-selftest.js (the relay table, the stack,
# the page's scripts). Print only, never fails the check.
function Invoke-Proof3DPageCheck {
  $ErrorActionPreference = 'Continue'
  $node = Get-Command node -ErrorAction SilentlyContinue
  if (-not $node) { '3D Proof page: not checked (node is not installed)'; return }
  $p3 = Join-Path $root 'ui\proof3d'
  if (-not (Test-Path $p3)) { '3D Proof page: not checked (no ui\proof3d folder)'; return }
  $bad = @(Get-ChildItem $p3 -Filter *.js | ForEach-Object {
    $o = @(& $node.Source --check $_.FullName 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE) { '3D Proof page: syntax problem in ' + $_.Name + ': ' + (($o | Where-Object { $_ -match '\w*Error:' } | Select-Object -First 1)) }
  })
  if ($bad.Count) { $bad; return }
  $o = @(& $node.Source (Join-Path $p3 'p3-selftest.js') 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ })
  if ($LASTEXITCODE) { '3D Proof page: not checked: ' + ($o | Select-Object -First 1) } else { $o }
  # branch opencascade: Exact 3D (ui\proof3d\occ, OpenCascade from ui\shapebuilder\vendor): syntax, then occ-selftest.js,
  # which loads the wasm from disk and builds the stones. Only problems are printed, so the OK lines stay seven.
  $occ = Join-Path $p3 'occ'
  if (Test-Path (Join-Path $occ 'occ-selftest.js')) {
    $bad = @(Get-ChildItem $occ -Filter *.js | ForEach-Object {
      $s = @(& $node.Source --check $_.FullName 2>&1 | ForEach-Object { "$_" })
      if ($LASTEXITCODE) { 'exact 3D: syntax problem in ' + $_.Name + ': ' + (($s | Where-Object { $_ -match '\w*Error:' } | Select-Object -First 1)) }
    })
    if ($bad.Count) { $bad; return }
    $s = @(& $node.Source (Join-Path $occ 'occ-selftest.js') 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ })
    $code = $LASTEXITCODE
    $s | Where-Object { $_ -match '^exact 3D: ' }
    if ($code -and -not ($s | Where-Object { $_ -match '^exact 3D: ' })) { 'exact 3D: not checked: ' + ($s | Select-Object -Last 1) }
  }
}

# tools\make-workspace.ps1 -Update on two small sample workspaces in the private folder (never this PC's own workspaces):
# one written as CorelDRAW usually writes it, one with self-closing bars and the guid not the first attribute. Other bars
# must be kept and the DeepCarve parts added once. The usual one also has the DeepCarve window's old docker (a floating
# group's open tab, its remembered state, copies of its definitions): it must be gone, the Orders docker kept, and a second
# run must change nothing. Print only, never fails the check.
$workspaceCheck = @'
param([string]$Dir, [string]$Root)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$tools = '3f9c2e85-6a1d-4b7e-9c40-d2e8a1b57f06'; $dcMenu = '0d4aa852-0fc0-44e6-80d4-eb7c93ca2eb6'; $help = '71f8ffd6-46bd-43a3-8256-5412bc2d7741'
$other = 'aaaaaaaa-0000-4000-8000-000000000001'; $other2 = 'aaaaaaaa-0000-4000-8000-000000000002'
$menuBar = 'f3016f3c-2847-4557-b61a-a2d05319cf18'; $dcCopy = '2c9cb03a-2aa6-4011-8dcc-8ce7592eaef8'; $dockers = '3eaa9bbe-28fd-4672-9128-02974ee96332'
# the DeepCarve window's old docker and hosted control (it floats on its own since 2026-12-07): step 2h takes them out
$oldWin = '0d2ce4a1-6397-4478-ae11-28ffb30b99b1'; $oldHost = 'f6e2b6b0-a3bc-487d-8a3e-e3fbefdfa9d5'
$samples = @{
  'usual' = '<workspace><items><itemData guid="207edabc-a32e-4c6c-ab8b-3c127afd60ff" type="checkButton" check="*Docker(&apos;' + $oldWin + '&apos;)"/>' +
    '<itemData guid="' + $oldHost + '" type="wpfhost"/></items><commandBars>' +
    '<commandBarData guid="' + $tools + '" type="toolbar"><toolbar type="toolbar" dock="top"><item guidRef="11111111-0000-4000-8000-000000000000"></item></toolbar></commandBarData>' +
    '<commandBarData guid="' + $other + '" type="toolbar" userCaption="Shop bar"><toolbar type="toolbar"><item guidRef="22222222-0000-4000-8000-000000000000"></item></toolbar></commandBarData>' +
    '<commandBarData guid="' + $menuBar + '" type="menuBar"><menu><modeData mode="a"><item guidRef="' + $help + '"></item></modeData></menu></commandBarData>' +
    '<commandBarData guid="' + $dcCopy + '" type="menu"><menu><item guidRef="d0a2d56e-0b49-4a6b-8dfa-6cf5815749a8"></item></menu></commandBarData>' +
    '<commandBarData guid="' + $dockers + '" type="menu"><menu><item guidRef="fe84c719-73a6-4d0b-9c73-479431f21393"/></menu></commandBarData>' +
    '</commandBars><layout><toolbar guidRef="33333333-0000-4000-8000-000000000000" dock="top"/>' +
    '<float><frame guid="44444444-0000-4000-8000-000000000000"><container><dockHost dock="fill"><viewHost guid="55555555-0000-4000-8000-000000000000" category="view+docker" selectedView="' + $oldWin + '" dock="fill">' +
    '<dockerData guidRef="e6ab395f-e56f-403b-a33b-770406ce73fb" category="view+docker"/><dockerData guidRef="' + $oldWin + '" category="view+docker"/></viewHost></dockHost></container></frame></float>' +
    '<container guidRef="' + $oldWin + '" collapsed="false"/></layout></workspace>'
  'selfclosing' = '<workspace><commandBars>' +
    '<commandBarData type="toolbar" guid="' + $tools + '"/>' +
    '<commandBarData guid="' + $other + '" type="toolbar" userCaption="Shop bar"><toolbar type="toolbar"><item guidRef="22222222-0000-4000-8000-000000000000"></item></toolbar></commandBarData>' +
    '<commandBarData type="menuBar" guid="' + $menuBar + '"><menu><modeData mode="a"><item type="menu" guidRef="' + $help + '"/></modeData></menu></commandBarData>' +
    '<commandBarData type="menu" guid="' + $dcCopy + '"/>' +
    '<commandBarData guid="' + $other2 + '" type="toolbar" userCaption="Second shop bar"><toolbar type="toolbar"></toolbar></commandBarData>' +
    '<commandBarData type="menu" guid="' + $dockers + '"><menu></menu></commandBarData>' +
    '</commandBars><layout><toolbar guidRef="33333333-0000-4000-8000-000000000000" dock="top"/></layout></workspace>'
}
# the same bars, but the old docker alone in a floating frame (as the old help said to drag it out) and alone in a group
# docked at the side next to the Orders docker's group: no empty group or empty floating frame may be left
$samples['lone'] = $samples['usual'].Substring(0, $samples['usual'].IndexOf('<layout>')) +
  '<layout><frame guidRef="Framework_MainFrame"><container guid="60000000-0000-4000-8000-000000000001"><dockHost guid="60000000-0000-4000-8000-000000000002" dock="right">' +
  '<viewHost guid="77777777-0000-4000-8000-000000000000" category="view+docker" selectedView="e6ab395f-e56f-403b-a33b-770406ce73fb"><dockerData guidRef="e6ab395f-e56f-403b-a33b-770406ce73fb" category="view+docker"/></viewHost>' +
  '<viewHost guid="88888888-0000-4000-8000-000000000000" category="view+docker" selectedView="' + $oldWin + '"><dockerData guidRef="' + $oldWin + '" category="view+docker"/></viewHost></dockHost></container>' +
  '<float><frame guid="66666666-0000-4000-8000-000000000000" category="host+view+docker"><container guid="66666666-0000-4000-8000-000000000001"><dockHost guid="66666666-0000-4000-8000-000000000002" dock="fill">' +
  '<viewHost guid="66666666-0000-4000-8000-000000000003" category="view+docker" selectedView="' + $oldWin + '" dock="fill"><dockerData guidRef="' + $oldWin + '" category="view+docker"/></viewHost></dockHost></container></frame></float></frame>' +
  '<frame guidRef="66666666-0000-4000-8000-000000000000"><placement rectInitial="275,440,600,1000"/></frame><container guidRef="66666666-0000-4000-8000-000000000001"/><container guidRef="66666666-0000-4000-8000-000000000002"/>' +
  '<container guidRef="88888888-0000-4000-8000-000000000000"/><container guidRef="' + $oldWin + '" collapsed="false"/></layout></workspace>'
$bad = @()
foreach ($name in $samples.Keys) {
  $ws = Join-Path $Dir ('workspace-' + $name)
  if (Test-Path $ws) { Remove-Item $ws -Recurse -Force }
  New-Item -ItemType Directory -Force $ws | Out-Null
  $file = Join-Path $ws 'DeepCarve.cdws'
  $zip = [IO.Compression.ZipFile]::Open($file, 'Create')
  $w = New-Object IO.StreamWriter ($zip.CreateEntry('content/workspace.xml').Open()), (New-Object Text.UTF8Encoding $false)
  $w.Write($samples[$name]); $w.Dispose(); $zip.Dispose()
  try { $null = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Root 'tools\make-workspace.ps1') -Update -WorkspaceDir $ws 2>&1 }
  catch { $bad += "$($name): the script stopped: $($_.Exception.Message)"; continue }
  if ($LASTEXITCODE) { $bad += "$($name): the script failed"; continue }
  $zip = [IO.Compression.ZipFile]::OpenRead($file)
  try { $r = New-Object IO.StreamReader ($zip.GetEntry('content/workspace.xml').Open()); $xml = $r.ReadToEnd(); $r.Dispose() } finally { $zip.Dispose() }
  try { [void][xml]$xml } catch { $bad += "$($name): the workspace is no longer well-formed"; continue }
  if ($xml -notmatch ('guid="' + $other + '"[^>]*userCaption="Shop bar"><toolbar')) { $bad += "$($name): another toolbar was lost" }
  if ($name -eq 'selfclosing' -and $xml -notmatch ('guid="' + $other2 + '"')) { $bad += "$($name): the bar after a self-closing one was lost" }
  if (([regex]::Matches($xml, 'guid="' + $tools + '"')).Count -ne 1) { $bad += "$($name): the DeepCarve Tools toolbar is not declared once" }
  if ($xml -notmatch ('guidRef="' + $help + '"[^>]*?(/>|></item>)<item guidRef="' + $dcMenu + '">')) { $bad += "$($name): the DeepCarve menu is not after Help" }
  if ($xml -notmatch 'dde56d14-1179-499c-aaa8-72564f297c9c') { $bad += "$($name): the DeepCarve window is not in Window > Dockers" }
  if ($xml -match $oldWin -or $xml -match $oldHost) { $bad += "$($name): the old DeepCarve window docker is still in the workspace" }
  if ($name -eq 'lone') {
    if ($xml -match '<viewHost\b[^>]*?(/>|>\s*</viewHost>)') { $bad += "$($name): an empty docker group was left" }
    if ($xml -match '66666666-0000-4000-8000-00000000000') { $bad += "$($name): the old docker's empty floating frame (or its remembered place) was left" }
    if ($xml -match '88888888-0000-4000-8000-000000000000') { $bad += "$($name): the old docker's empty docked group was left" }
    if ($xml -notmatch '<viewHost guid="77777777-0000-4000-8000-000000000000"[^>]*><dockerData guidRef="e6ab395f') { $bad += "$($name): the DeepCarve Orders docker's group was changed" }
  }
  if ($name -ne 'selfclosing') {
    if ($xml -notmatch 'dockerData guidRef="e6ab395f-e56f-403b-a33b-770406ce73fb"') { $bad += "$($name): the DeepCarve Orders docker was taken out with the old window docker" }
    if ($xml -match 'itemData guid="207edabc') { $bad += "$($name): a copy of Show DeepCarve window that shows the old docker was kept" }
    # running it again changes nothing
    try { $null = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Root 'tools\make-workspace.ps1') -Update -WorkspaceDir $ws 2>&1 }
    catch { $bad += "$($name): the second run stopped: $($_.Exception.Message)"; continue }
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    try { $r = New-Object IO.StreamReader ($zip.GetEntry('content/workspace.xml').Open()); $again = $r.ReadToEnd(); $r.Dispose() } finally { $zip.Dispose() }
    if ($again -ne $xml) { $bad += "$($name): a second run changed the workspace again" }
  }
}
# tools\make-update-key.ps1 -Setup with made-up keys in the private folder (2026-12-10; never tools\update-key.txt): the
# small setup for the website takes its own key when there is one, says so when it had to take the add-on's key, and
# is left without a key file when there is none. Its problems are listed here too, so the check keeps its seven lines.
try {
  $keys = Join-Path $Dir 'keys'
  if (Test-Path -LiteralPath $keys) { Remove-Item -LiteralPath $keys -Recurse -Force }
  New-Item -ItemType Directory -Force $keys | Out-Null
  $script = Join-Path $Root 'tools\make-update-key.ps1'
  $addonKey = Join-Path $keys 'addon.txt'; $siteKey = Join-Path $keys 'site.txt'; $none = Join-Path $keys 'none.txt'
  [IO.File]::WriteAllText($addonKey, "selftest-not-a-real-key-addon`r`n")
  [IO.File]::WriteAllText($siteKey, "`r`n  selftest-not-a-real-key-site  `r`n")
  function KeyRun([string]$key, [string]$fallback, [string]$out) { return "$(& $script -Setup -KeyFile $key -FallbackFile $fallback -Out (Join-Path $keys $out))" }
  function KeyHex([string]$name) { $f = Join-Path $keys $name; if (Test-Path -LiteralPath $f) { return [BitConverter]::ToString([IO.File]::ReadAllBytes($f)) }; return '' }
  $plain = "$(& $script -KeyFile $addonKey -Out (Join-Path $keys 'plain.key'))"
  if ($plain -ne 'Update key: embedded' -or -not (KeyHex 'plain.key').StartsWith('44-43-4B-31-')) { $bad += 'key script: the add-on key is not written as before' }
  if ((KeyRun $siteKey $addonKey 'own.key') -ne 'Setup key: its own key embedded') { $bad += 'key script: a setup key of its own is not reported as its own' }
  if (-not (KeyHex 'own.key') -or (KeyHex 'own.key') -eq (KeyHex 'plain.key')) { $bad += 'key script: with a key of its own the small setup still got the add-on key' }
  if ((KeyRun $none $addonKey 'shared.key') -notlike '*add-on*update key embedded*' -or (KeyHex 'shared.key') -ne (KeyHex 'plain.key')) { $bad += 'key script: without a setup key the add-on key is not used and said' }
  if ((KeyRun $addonKey $addonKey 'twice.key') -notlike '*add-on*update key embedded*') { $bad += 'key script: the same key saved twice counts as a key of its own' }
  [IO.File]::WriteAllText((Join-Path $keys 'gone.key'), 'old')
  if ((KeyRun $none $none 'gone.key') -ne 'Setup key: not found, the small setup cannot download' -or (KeyHex 'gone.key')) { $bad += 'key script: without any key an old key file is left for the build' }
  # tools\check-no-key.ps1 (make-setup.ps1 -Register runs it on the registration setup): finds a made-up key embedded the
  # way the builds embed it (and as text), never prints it, and passes a file without it
  $scan = Join-Path $Root 'tools\check-no-key.ps1'
  $held = Join-Path $keys 'held.exe'; $clean = Join-Path $keys 'clean.exe'
  $junk = [byte[]](1..200 | ForEach-Object { $_ % 251 })
  [IO.File]::WriteAllBytes($held, [byte[]]($junk + [IO.File]::ReadAllBytes((Join-Path $keys 'plain.key')) + $junk))
  [IO.File]::WriteAllBytes($clean, [byte[]]($junk + $junk))
  $o1 = "$(& powershell -NoProfile -ExecutionPolicy Bypass -File $scan -Exe $held -KeyFile $addonKey)"; $c1 = $LASTEXITCODE
  $o2 = "$(& powershell -NoProfile -ExecutionPolicy Bypass -File $scan -Exe $clean -KeyFile $addonKey)"; $c2 = $LASTEXITCODE
  [IO.File]::WriteAllBytes($held, [byte[]]($junk + [Text.Encoding]::UTF8.GetBytes('x selftest-not-a-real-key-addon y')))
  $o3 = "$(& powershell -NoProfile -ExecutionPolicy Bypass -File $scan -Exe $held -KeyFile $addonKey)"; $c3 = $LASTEXITCODE
  if ($c1 -ne 1 -or $o1 -notlike '*download key is inside*embedded*') { $bad += 'no-key check: a key embedded as the builds embed it is not found' }
  if ($c3 -ne 1 -or $o3 -notlike '*download key is inside*as text*') { $bad += 'no-key check: a key as text is not found' }
  if ($c2 -ne 0 -or $o2 -notlike 'No download key in clean.exe (1 key looked for*') { $bad += 'no-key check: a file without the key is refused' }
  if (($o1 + $o2 + $o3) -like '*selftest-not-a-real-key*') { $bad += 'no-key check: the key is printed' }
  Remove-Item -LiteralPath $keys -Recurse -Force
} catch { $bad += "key script: stopped: $($_.Exception.Message)" }
if ($bad.Count) { $bad | ForEach-Object { 'workspace script: ' + $_ } } else { 'workspace script OK' }
'@
function Invoke-WorkspaceCheck {
  $ErrorActionPreference = 'Continue'
  $script = Join-Path $dir 'workspacecheck.ps1'
  [IO.File]::WriteAllText($script, $workspaceCheck)
  & powershell -NoProfile -ExecutionPolicy Bypass -File $script -Dir $dir -Root $root
}

if ($LASTEXITCODE -eq 0 -and -not ($lines | Where-Object { $_ -match ': error ' })) { $lines; 'check build OK'; Invoke-OtherBuilds; Invoke-SelfTests; Invoke-PageCheck; Invoke-ShapeBuilderIdCheck; Invoke-Proof3DPageCheck; Invoke-WorkspaceCheck } else { $lines; "check build FAILED ($(@($lines | Where-Object { $_ -match ': error ' }).Count) errors)" }
# the Trial edition: the trial gate's own builds and its self-test (key check, removal / restore in a temp folder): tools\check-license.ps1 (docs\Trial-Merge.md)
if (-not ($lines | Where-Object { $_ -match ': error ' })) { & (Join-Path $PSScriptRoot 'check-license.ps1') -Name $Name }
