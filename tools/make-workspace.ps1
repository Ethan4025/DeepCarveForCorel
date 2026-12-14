# Makes the "DeepCarve" CorelDRAW workspace on this PC.
#
# It starts from this user's own Default workspace (_default.cdws: the standard CorelDRAW layout with
# whatever this user has changed in it), then:
#   - docks the DeepCarve Orders docker on the right, open;
#   - names the workspace "DeepCarve".
#   - adds the DeepCarve Tools toolbar (drop-downs of design tools) below the standard toolbars, and
#     takes out the first DeepCarve toolbar (menu, Orders, Proof, Plot, Save, Settings) of earlier versions;
#   - adds the DeepCarve menu to the menu bar, after Help (its contents are in Addon\AppUI.xslt);
# Nothing is taken from any other workspace file. Close CorelDRAW before running this: it writes its
# workspace files when it exits, and lists a new workspace only when it starts.
#
#   powershell -ExecutionPolicy Bypass -File tools\make-workspace.ps1 [-Force | -Update]
#
#   -Force   makes the workspace again from the Default workspace (its own layout changes are lost).
#   -Update  keeps the DeepCarve workspace as it is now (where its bars and dockers are) and only
#            brings the DeepCarve toolbars, the DeepCarve menu and the DeepCarve entries of
#            Window > Dockers up to date, and takes out the old DeepCarve window docker (the
#            DeepCarve window floats on its own since 2026-12-07) (safe to run again).
#   -AddonsDir  where CorelDRAW's Addons folder is, when it is not in its usual place (the setup
#            program passes it).
#   -IconDir no longer used and ignored: kept so an older caller that still passes it does not fail.
param([switch]$Force, [switch]$Update, [string]$IconDir, [string]$AddonsDir, [string]$WorkspaceDir)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

$wsDir  = if ($WorkspaceDir) { $WorkspaceDir } else { Join-Path $env:APPDATA 'Corel\CorelDRAW Graphics Suite 2026\Draw\Workspace' }   # -WorkspaceDir: a test copy
$source = Join-Path $wsDir '_default.cdws'
$target = Join-Path $wsDir 'DeepCarve.cdws'
$addons = if ($AddonsDir) { $AddonsDir } else { 'C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64\Addons' }
$docker = 'e6ab395f-e56f-403b-a33b-770406ce73fb'
$bar    = '0b133e78-c697-4e43-892a-00ce6da9ee29'          # the retired first DeepCarve toolbar (removed when found)
$menu   = '2726163f-9d30-4264-847c-41c7ad6f2736'          # a menu earlier versions of this script added
# the DeepCarve Tools toolbar: one item, the control that draws the design-tool drop-downs
$toolsBar  = '3f9c2e85-6a1d-4b7e-9c40-d2e8a1b57f06'
$toolsItem = '8d4e2a17-3c6b-4f0e-b1a9-6e2d7c5f9b31'
# the DeepCarve menu: its entry (Addon\AppUI.xslt), CorelDRAW's menu bar and its Help menu entry
$dcMenu   = '0d4aa852-0fc0-44e6-80d4-eb7c93ca2eb6'
$menuBar  = 'f3016f3c-2847-4557-b61a-a2d05319cf18'
$helpItem = '71f8ffd6-46bd-43a3-8256-5412bc2d7741'

if (-not $Update -and -not (Test-Path $source)) { throw "The Default workspace was not found: $source. Start CorelDRAW once in the Default workspace first." }
if (-not $WorkspaceDir -and (Get-Process -Name 'CorelDRW' -ErrorAction SilentlyContinue)) { throw 'CorelDRAW is running. Close it first (it writes its workspace files when it exits), then run this again.' }
if ($Update -and -not (Test-Path $target)) { throw "There is no DeepCarve workspace to update yet: $target. Run this without -Update first." }
if ((Test-Path $target) -and -not $Force -and -not $Update) { throw "The DeepCarve workspace already exists: $target. Use -Update to bring its toolbars up to date, or -Force to make it again (its layout changes are lost)." }
if ($Update) { $source = $target }
# How the toolbar's buttons are drawn: a size larger than CorelDRAW's standard bars, icon only, with
# the frame CorelDRAW's toolbox buttons show under the pointer.
$barLook = [ordered]@{ itemFace = 'imageOnly'; imageSize = 'medium'; buttonTheme = 'ToolbarButton' }

$utf8 = New-Object System.Text.UTF8Encoding $false
function Read-Entry($zip, $name) {
  $e = $zip.GetEntry($name); if (-not $e) { return $null }
  $r = New-Object System.IO.StreamReader ($e.Open()), $utf8
  try { $r.ReadToEnd() } finally { $r.Dispose() }
}
function Write-Entry($zip, $name, $text) {
  $old = $zip.GetEntry($name); if ($old) { $old.Delete() }
  $w = New-Object System.IO.StreamWriter ($zip.CreateEntry($name, 'Optimal').Open()), $utf8
  try { $w.Write($text) } finally { $w.Dispose() }
}

# One command bar's whole declaration (<commandBarData ... guid="..." ...> ... </commandBarData>), or a self-closing one
# (<commandBarData ... guid="..." .../>), with the guid anywhere among its attributes. A self-closing bar never runs on
# into the next bar's end tag (that would take the next bar with it). Returns a regex Match.
function Find-Bar([string]$text, [string]$guid) {
  ([regex]('(?s)<commandBarData\b[^>]*?\sguid="' + [regex]::Escape($guid) + '"[^>]*?(/>|>.*?</commandBarData>)')).Match($text)
}

# One menu or toolbar item (<item ... guidRef="..." .../> or <item ...></item>), the guidRef anywhere among its attributes.
function Find-Item([string]$text, [string]$guid) {
  ([regex]('<item\b[^>]*?\sguidRef="' + [regex]::Escape($guid) + '"[^>]*?(/>|>\s*</item>)')).Match($text)
}

$tmp = "$target.tmp"; $zip = $null; $backup = $null
try {
  Copy-Item $source $tmp -Force
  $zip = [System.IO.Compression.ZipFile]::Open($tmp, 'Update')
  $xml = Read-Entry $zip 'content/workspace.xml'
  if (-not $xml) { throw 'The Default workspace holds no content/workspace.xml.' }
  $notes = @()

  # 1. (Removed 2026-12-04) Another design add-on's menu entries used to be taken out here; that needed reading
  #    that add-on's own folders, which this project never reads. Its entries stay in the menus.

  # 2. The DeepCarve Orders docker: first in the group of dockers on the right, selected and open.
  #    Wherever CorelDRAW had recorded it before (collapsed, floating, on the left) is dropped first.
  if (-not $Update) {
  $own = [regex]('<dockerData\s+guidRef="' + $docker + '"[^>]*?(/>|>\s*</dockerData>)')
  $xml = $own.Replace($xml, '')
  $host_ = [regex]'<viewHost\b[^>]*\bcategory="view\+docker"[^>]*\bdock="right"[^>]*>'
  $m = $host_.Match($xml)
  if ($m.Success) {
    $tag = $m.Value
    $tag = [regex]::Replace($tag, '\s+userCollapsed="[^"]*"', '')
    $tag = [regex]::Replace($tag, '\s+userVisibility="[^"]*"', '')
    if ($tag -match 'selectedView="') { $tag = [regex]::Replace($tag, 'selectedView="[^"]*"', "selectedView=`"$docker`"") }
    else { $tag = $tag -replace '>$', " selectedView=`"$docker`">" }
    $tag = [regex]::Replace($tag, 'dockHost\.size="\((\d+),(\d+)\)"', 'dockHost.size="(380,$2)"')
    $xml = $xml.Substring(0, $m.Index) + $tag + "<dockerData guidRef=`"$docker`" category=`"view+docker`"/>" + $xml.Substring($m.Index + $m.Length)
    $notes += 'DeepCarve Orders docker docked on the right'
  } else {
    $notes += 'No docker group on the right was found: open the docker once from Window > Dockers > DeepCarve Orders'
  }
  }

  # 2b. The first DeepCarve toolbar (menu, Orders, Proof, Plot, Save, Settings) is retired: its
  #     declaration and its place in the layout are taken out. The DeepCarve Tools toolbar takes its place.
  $oldLay  = ([regex]('<toolbar\s+guidRef="' + $bar + '"[^>]*?(/>|>\s*</toolbar>)')).Match($xml)
  $hasTools = $xml -match ('<toolbar\s+guidRef="' + $toolsBar + '"')
  if ($oldLay.Success) {
    $put = if ($hasTools) { '' } else { '<toolbar guidRef="' + $toolsBar + '" dock="top"/>' }
    $xml = $xml.Substring(0, $oldLay.Index) + $put + $xml.Substring($oldLay.Index + $oldLay.Length)
    $notes += 'DeepCarve toolbar taken out of the layout'
  }
  $oldDecl = Find-Bar $xml $bar
  if ($oldDecl.Success) { $xml = $xml.Substring(0, $oldDecl.Index) + $xml.Substring($oldDecl.Index + $oldDecl.Length); $notes += 'DeepCarve toolbar removed' }
  $xml = [regex]::Replace($xml, '<container\s+guidRef="' + $bar + '"[^>]*?(/>|>\s*</container>)', '')   # its remembered state
  # a DeepCarve menu declared by an even earlier version
  $old = Find-Bar $xml $menu
  if ($old.Success) { $xml = $xml.Substring(0, $old.Index) + $xml.Substring($old.Index + $old.Length) }

  # 2c. The DeepCarve Tools toolbar (the drop-downs of design tools), docked under the standard toolbars.
  $tItems = '<item guidRef="' + $toolsItem + '"></item>'
  $look = ($barLook.Keys | ForEach-Object { ' ' + $_ + '="' + $barLook[$_] + '"' }) -join ''
 $decl = '<commandBarData guid="' + $toolsBar + '" type="toolbar" nonLocalizableName="DeepCarve Tools" userCaption="DeepCarve Tools"><toolbar type="toolbar" dock="top"' + $look + '>' + $tItems + '</toolbar></commandBarData>'
  $m = Find-Bar $xml $toolsBar
  if ($m.Success) { $xml = $xml.Substring(0, $m.Index) + $decl + $xml.Substring($m.Index + $m.Length); $notes += 'DeepCarve Tools toolbar brought up to date' }
  else {
    $end = $xml.LastIndexOf('</commandBars>')
    if ($end -lt 0) { throw 'The workspace holds no commandBars section.' }
    $xml = $xml.Substring(0, $end) + $decl + $xml.Substring($end)
    $notes += 'DeepCarve Tools toolbar added'
  }
  if ($xml -notmatch ('<toolbar\s+guidRef="' + $toolsBar + '"')) {
    # in the layout: after the last toolbar docked at the top of the main frame
    $tops = [regex]::Matches($xml, '<toolbar\s+guidRef="[0-9a-fA-F-]{36}"[^>]*\bdock="top"[^>]*?(/>|>\s*</toolbar>)')
    $lay = $xml.IndexOf('<layout>')
    $last = $tops | Where-Object { $_.Index -gt $lay } | Select-Object -Last 1
    if ($last -and $lay -ge 0) {
      $at = $last.Index + $last.Length
      $xml = $xml.Substring(0, $at) + '<toolbar guidRef="' + $toolsBar + '" dock="top"/>' + $xml.Substring($at)
      $notes += 'DeepCarve Tools toolbar placed under the standard toolbars'
    } else { $notes += 'Show the DeepCarve Tools toolbar from Window > Toolbars > DeepCarve Tools' }
  }

  # 2d. The DeepCarve menu (declared in Addon\AppUI.xslt) in the menu bar, right after Help, in each menu-bar
  #     mode that has Help. Skipped where it is already there, so running this again changes nothing.
  $mb = Find-Bar $xml $menuBar
  if ($mb.Success) {
    $count = @{ n = 0 }
    $helpRx = [regex]('<item\b[^>]*?\sguidRef="' + $helpItem + '"[^>]*?(/>|>\s*</item>)')
    $block = ([regex]'(?s)<modeData\b[^>]*>.*?</modeData>').Replace($mb.Value, [System.Text.RegularExpressions.MatchEvaluator]{
      param($m)
      $v = $m.Value
      if ($v -match ('guidRef="' + $dcMenu + '"')) { return $v }
      $h = $helpRx.Match($v)
      if (-not $h.Success) { return $v }
      $count.n++
      $at = $h.Index + $h.Length
      return $v.Substring(0, $at) + '<item guidRef="' + $dcMenu + '"></item>' + $v.Substring($at)
    })
    if ($count.n -gt 0) {
      $xml = $xml.Substring(0, $mb.Index) + $block + $xml.Substring($mb.Index + $mb.Length)
      $notes += 'DeepCarve menu added to the menu bar'
    } elseif ($mb.Value -match ('guidRef="' + $dcMenu + '"')) { $notes += 'DeepCarve menu already in the menu bar' }
    else { $notes += 'The menu bar has no Help menu: the DeepCarve menu was not added (the add-on adds it while CorelDRAW runs)' }
  } else { $notes += 'No menu bar was found: the DeepCarve menu was not added (the add-on adds it while CorelDRAW runs)' }

  # 2e. The Shape Builder entry of the DeepCarve menu (item 41a23fc3, Addon\AppUI.xslt), after Shapes, when this
  #     workspace keeps its own copy of the DeepCarve menu (2c9cb03a). Skipped where it is already there.
  $dcMenuBar = '2c9cb03a-2aa6-4011-8dcc-8ce7592eaef8'; $sbItem = '41a23fc3-be42-4c9f-a2d8-dabc20cc7046'; $shapesItem = 'd0a2d56e-0b49-4a6b-8dfa-6cf5815749a8'
  $dm = Find-Bar $xml $dcMenuBar
  $menuCopy = $dm.Success -and $dm.Value -match '</menu>'          # a self-closing copy has no entries to add to
  if (-not $menuCopy) { $notes += 'This workspace keeps no copy of the DeepCarve menu: nothing added to it (the add-on''s own menu is used)' }
  if ($menuCopy -and $dm.Value -notmatch ('guidRef="' + $sbItem + '"')) {
    $s = Find-Item $dm.Value $shapesItem
    $v = if ($s.Success) { $dm.Value.Substring(0, $s.Index + $s.Length) + '<item guidRef="' + $sbItem + '"></item>' + $dm.Value.Substring($s.Index + $s.Length) }
         else { $dm.Value -replace '</menu>', ('<item guidRef="' + $sbItem + '"></item></menu>') }
    $xml = $xml.Substring(0, $dm.Index) + $v + $xml.Substring($dm.Index + $dm.Length)
    $notes += 'Shape Builder added to the DeepCarve menu'
  }

  # 2e2. The Paint, Effects, Design and Library entries of the DeepCarve menu (Addon\AppUI.xslt, 2026-12-06): Paint
  #      after Granite, Effects after the Shape Builder (or Shapes), Design after Effects, Library after Design, when
  #      this workspace keeps its own copy of the DeepCarve menu. Each one is skipped where it is already there; with
  #      nothing to follow it goes at the end. (Round 2 also fixed these regexes: their backslashes had been lost, so
  #      "\s" read as "s" and nothing was ever found.)
  $graniteItem = '12b82eac-4098-4769-b5ba-f4b7c1361928'; $effectsItem = '9eae5f6f-b084-4729-8817-7bb592369ac6'
  $designItem = '226004a3-5f66-4e4f-87bb-7b11a185efba'
  foreach ($add in @(@('8e6f5119-ea23-4a84-a5da-bb382f58a1e3', @($graniteItem), 'Paint'),
                     @($effectsItem, @($sbItem, $shapesItem), 'Effects'),
                     @($designItem, @($effectsItem, $sbItem, $shapesItem), 'Design'),
                     @('11357510-b60c-4a67-b3cb-cdab5d5955dd', @($designItem, $effectsItem, $sbItem, $shapesItem), 'Library'),
                     # Emblems (owner Q1, 2026-12-08: its own drop-down; 2026-12-09): right after the Library
                     @('960fe31f-c485-43f2-baf5-19b282d7b916', @('11357510-b60c-4a67-b3cb-cdab5d5955dd', $designItem, $effectsItem, $sbItem, $shapesItem), 'Emblems'),
                     # the 3D Proof (2026-12-07): after Effects (or the Shape Builder, or Shapes); after Design and Library
                     # in this list, so they keep their places when they were missing too
                     @('514ec90b-42d6-4169-b0a0-3b389162b7f3', @($effectsItem, $sbItem, $shapesItem), '3D Proof'),
                     # DeepCarve Pricing (owner, 2026-12-09): after the 3D Proof
                     @('0a2892d5-c7be-410f-828f-b251fb68fab0', @('514ec90b-42d6-4169-b0a0-3b389162b7f3', $effectsItem, $sbItem, $shapesItem), 'Pricing'),
                     # Make proof (owner, 2026-12-09: the Proofs tab is gone): after Pricing
                     @('dfc124e1-132d-4723-9841-33f6733c23b6', @('0a2892d5-c7be-410f-828f-b251fb68fab0', '514ec90b-42d6-4169-b0a0-3b389162b7f3', $effectsItem, $sbItem, $shapesItem), 'Make proof'),
                     # the DeepCarve window (2026-12-06): "Show DeepCarve window" after "Show DeepCarve Tools docker"
                     @('207edabc-a32e-4c6c-ab8b-3c127afd60ff', @('8df92c8d-8363-4639-9994-454a615f9f18'), 'Show DeepCarve window'))) {
    $dm = Find-Bar $xml $dcMenuBar
    if (-not $menuCopy -or -not $dm.Success -or $dm.Value -match ('guidRef="' + $add[0] + '"')) { continue }
    $v = $null
    foreach ($after in $add[1]) {
      $s = Find-Item $dm.Value $after
      if ($s.Success) { $v = $dm.Value.Substring(0, $s.Index + $s.Length) + '<item guidRef="' + $add[0] + '"></item>' + $dm.Value.Substring($s.Index + $s.Length); break }
    }
    if (-not $v) { $v = $dm.Value -replace '</menu>', ('<item guidRef="' + $add[0] + '"></item></menu>') }
    $xml = $xml.Substring(0, $dm.Index) + $v + $xml.Substring($dm.Index + $dm.Length)
    $notes += ($add[2] + ' added to the DeepCarve menu')
  }

  # 2f. Window > Dockers: the DeepCarve Orders, DeepCarve Tools, Shape Builder and Settings dockers and the DeepCarve
  #     window (dde56d14, 2026-12-06). Addon\UserUI.xslt adds
  #     them, but CorelDRAW applies it only once per workspace, so a docker added to the add-on later never reaches a
  #     workspace it was already applied to. Each entry missing from the Dockers menu is added at its end (both modes,
  #     -Update too); entries already there are left alone, so running this again changes nothing.
  $dockersMenu = '3eaa9bbe-28fd-4672-9128-02974ee96332'
  # (aa42a79b: the 3D Proof docker, 2026-12-07; f57ce61b: the DeepCarve Pricing docker, owner 2026-12-09; 5bf82ec5: the
  #  Band docker, docs\BandBuilder-Plan.md 2026-12-14)
  $dockerItems = @('fe84c719-73a6-4d0b-9c73-479431f21393', 'e93b6d20-7a41-4c8f-a5d2-1f6c8b0e4d77', '830435b8-d55e-4447-b0cd-1c467e45d98f', 'aa42a79b-f2bc-4de3-bd58-75f692fde6c8', 'f57ce61b-7e18-46ff-92e1-47b3adecbf8e', '5bf82ec5-1290-44f6-a2db-f510162ecff8', '98b21060-1d54-4a7f-904c-20a9532a0a67', 'dde56d14-1179-499c-aaa8-72564f297c9c')
  $dk = Find-Bar $xml $dockersMenu
  if ($dk.Success) {
    $v = $dk.Value
    $missing = @($dockerItems | Where-Object { $v -notmatch ('guidRef="' + $_ + '"') })
    if ($missing.Count -gt 0) {
      $end = $v.LastIndexOf('</menu>')
      if ($end -ge 0) {
        $add = ($missing | ForEach-Object { '<item guidRef="' + $_ + '"/>' }) -join ''
        $v = $v.Substring(0, $end) + $add + $v.Substring($end)
        $xml = $xml.Substring(0, $dk.Index) + $v + $xml.Substring($dk.Index + $dk.Length)
        $notes += "$($missing.Count) DeepCarve docker entries added to Window > Dockers"
      } else { $notes += 'The Dockers menu has no item list: the DeepCarve dockers were not added to it (the DeepCarve menu opens them)' }
    }
  } else { $notes += 'No Dockers menu was found: the DeepCarve dockers were not added to it (the DeepCarve menu opens them)' }

  # 2g. The main docker is "DeepCarve Orders" since 2026-12-06 (Addon\AppUI.xslt; its guid did not change). A workspace
  #     that kept its own copy of the old captions gets the new ones: the docker (e6ab395f), its Window > Dockers button
  #     (fe84c719) and the DeepCarve menu's "Show DeepCarve docker" (b236255b). Nothing changes where they are not there.
  $renames = @{ n = 0 }
  foreach ($r in @(@('dockerData', $docker, 'DeepCarve', 'DeepCarve Orders'),
                   @('itemData', 'fe84c719-73a6-4d0b-9c73-479431f21393', 'DeepCarve', 'DeepCarve Orders'),
                   @('itemData', 'b236255b-e48e-4c30-bb93-b6e64a568eb9', 'Show DeepCarve docker', 'Show DeepCarve Orders docker'))) {
    $rx = [regex]('<' + $r[0] + '\s+guid="' + $r[1] + '"[^>]*>')
    $xml = $rx.Replace($xml, [System.Text.RegularExpressions.MatchEvaluator]{
      param($m)
      $from = 'userCaption="' + $r[2] + '"'
      if ($m.Value.Contains($from)) { $renames.n++; return $m.Value.Replace($from, 'userCaption="' + $r[3] + '"') }
      return $m.Value
    })
  }
  if ($renames.n -gt 0) { $notes += 'Main docker renamed "DeepCarve Orders"' }

  # 2h. The DeepCarve window floats on its own since 2026-12-07 (owner: "It should just float"; Docker\WindowFloat.cs)
  #     and is no longer a CorelDRAW docker. Its old docker (0d2ce4a1) is taken out of the layout wherever CorelDRAW
  #     recorded it (in a docker group, docked or floating; as a group's open tab; its remembered state), and a copy of
  #     its old definitions kept in this workspace (the docker, its hosted control f6e2b6b0, a button that still shows the
  #     old docker) is dropped, so no dockable copy is left. Its Window > Dockers entry (dde56d14, step 2f) stays: it shows
  #     and hides the floating window now. Nothing changes where none of it is found, so running this again changes nothing.
  $oldWin = '0d2ce4a1-6397-4478-ae11-28ffb30b99b1'; $oldWinHost = 'f6e2b6b0-a3bc-487d-8a3e-e3fbefdfa9d5'
  $beforeWin = $xml
  # the docker groups (viewHost) that held the old docker: one that is left with no docker is taken out after it
  $oldGroups = @([regex]::Matches($xml, '(?s)<viewHost\b[^>]*?\sguid="([^"]+)"[^>]*>(?:(?!</viewHost>).)*?guidRef="' + $oldWin + '"') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
  $xml = [regex]::Replace($xml, '<dockerData\b[^>]*?\sguidRef="' + $oldWin + '"[^>]*?(/>|>\s*</dockerData>)', '')
  $xml = [regex]::Replace($xml, '<container\b[^>]*?\sguidRef="' + $oldWin + '"[^>]*?(/>|>\s*</container>)', '')
  $xml = [regex]::Replace($xml, '\s+selectedView="' + $oldWin + '"', '')
  $xml = [regex]::Replace($xml, '(?s)<dockerData\b[^>]*?\sguid="' + $oldWin + '"[^>]*?(/>|>.*?</dockerData>)', '')
  $xml = [regex]::Replace($xml, '(?s)<itemData\b[^>]*?\sguid="' + $oldWinHost + '"[^>]*?(/>|>.*?</itemData>)', '')
  $xml = ([regex]('(?s)<itemData\b[^>]*?\sguid="(dde56d14-1179-499c-aaa8-72564f297c9c|207edabc-a32e-4c6c-ab8b-3c127afd60ff)"[^>]*?(/>|>.*?</itemData>)')).Replace($xml, [System.Text.RegularExpressions.MatchEvaluator]{
    param($m)
    if ($m.Value.Contains($oldWin)) { return '' }   # a copy that still shows the old docker: the add-on's own entry is used
    return $m.Value
  })
  # A docker group that held only the old docker is empty now (the old help said to drag the window out, so it was often
  # alone in a floating group). A floating frame left with no docker and no toolbar is taken out whole, with its
  # remembered place and the remembered state of its parts; an empty group docked at the side is taken out by itself.
  foreach ($g in $oldGroups) {
    $vh = [regex]::Match($xml, '(?s)<viewHost\b[^>]*?\sguid="' + [regex]::Escape($g) + '"[^>]*?(/>|>(.*?)</viewHost>)')
    if (-not $vh.Success -or $vh.Groups[2].Value -match '<dockerData\b') { continue }
    $fr = $null
    foreach ($f in [regex]::Matches($xml, '(?s)<frame\b[^>]*?\sguid="([^"]+)"[^>]*>(?:(?!<frame\b|</frame>).)*?</frame>')) {
      if ($f.Value.Contains('guid="' + $g + '"')) { $fr = $f; break }
    }
    $floating = $false
    if ($fr) { $fs = $xml.LastIndexOf('<float>', $fr.Index); $floating = $fs -ge 0 -and $xml.LastIndexOf('</float>', $fr.Index) -lt $fs }
    if ($floating -and $fr.Value -notmatch '<(dockerData|toolbar)\b') {
      $parts = @([regex]::Matches($fr.Value, '\sguid="([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
      $xml = $xml.Remove($fr.Index, $fr.Length)
      $fid = [regex]::Escape($fr.Groups[1].Value)
      $xml = [regex]::Replace($xml, '(?s)<frame\b[^>]*?\sguidRef="' + $fid + '"[^>]*?(/>|>(?:(?!<frame\b).)*?</frame>)', '')
      foreach ($p in $parts) { $xml = [regex]::Replace($xml, '<container\b[^>]*?\sguidRef="' + [regex]::Escape($p) + '"[^>]*?(/>|>\s*</container>)', '') }
    } else {
      $xml = $xml.Remove($vh.Index, $vh.Length)
      $xml = [regex]::Replace($xml, '<container\b[^>]*?\sguidRef="' + [regex]::Escape($g) + '"[^>]*?(/>|>\s*</container>)', '')
    }
  }
  if ($xml -ne $beforeWin) { $notes += 'The old DeepCarve window docker was taken out (the DeepCarve window floats on its own now)' }

  # icons of the retired toolbar's buttons are no longer used
  foreach ($e in @($zip.Entries | Where-Object { $_.FullName -like 'content/icons/*' -and $_.Name -match '^(3ea943c9|7cd1a6c1|0f1ecc11|f13d24cf|75e9aca9|2d7b1aa4|57e499bc)-' })) { $e.Delete() }

  [xml]$check = $xml                      # must still be well-formed before it is written
  Write-Entry $zip 'content/workspace.xml' $xml

  # 3. The name CorelDRAW shows.
  $now = (Get-Date).ToString('yyyy-MM-ddTHH:mm:sszzz'); $id = [guid]::NewGuid().ToString()
  Write-Entry $zip 'META-INF/metadata.xml' @"
<?xml version="1.0" encoding="UTF-8" ?>
<x:xmpmeta xmlns:x="adobe:ns:meta/">
    <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description rdf:about="" xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/" xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:ws="http://namespace.corel.com/workspace/metadata/1.0/">
            <xmp:CreateDate>$now</xmp:CreateDate>
            <xmp:ModifyDate>$now</xmp:ModifyDate>
            <xmp:MetadataDate>$now</xmp:MetadataDate>
            <xmpMM:DocumentID>$id</xmpMM:DocumentID>
            <xmpMM:InstanceID>$id</xmpMM:InstanceID>
            <dc:format>application/x-vnd.corel.zcf.workspace+zip</dc:format>
            <dc:title>
                <rdf:Alt>
                    <rdf:li xml:lang="x-default">DeepCarve</rdf:li>
                    <rdf:li xml:lang="en">DeepCarve</rdf:li>
                </rdf:Alt>
            </dc:title>
            <dc:description>
                <rdf:Alt>
                    <rdf:li xml:lang="x-default">The DeepCarve workspace: orders, proofs and plot files in the DeepCarve Orders docker on the right, with the DeepCarve menu and the DeepCarve Tools toolbar.</rdf:li>
                    <rdf:li xml:lang="en">The DeepCarve workspace: orders, proofs and plot files in the DeepCarve Orders docker on the right, with the DeepCarve menu and the DeepCarve Tools toolbar.</rdf:li>
                </rdf:Alt>
            </dc:description>
        </rdf:Description>
    </rdf:RDF>
</x:xmpmeta>
"@
  if (-not $zip.GetEntry('META-INF/links.xml')) { Write-Entry $zip 'META-INF/links.xml' "<?xml version=`"1.0`" encoding=`"UTF-8`" ?>`r`n<linkInfo />" }
  $zip.Dispose(); $zip = $null
  if (Test-Path $target) { $backup = "$target." + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.bak'; Copy-Item $target $backup }
  Move-Item $tmp $target -Force
} finally {
  if ($zip) { try { $zip.Dispose() } catch { } }
  if (Test-Path $tmp) { Remove-Item $tmp -Force -ErrorAction SilentlyContinue }
}
"Made $target"
if ($backup) { "  The earlier DeepCarve workspace was kept as $backup" }
$notes | ForEach-Object { "  $_" }
"Start CorelDRAW, then choose it in Window > Workspace, or in the DeepCarve Orders docker: menu > Settings > Switch to the DeepCarve workspace."
