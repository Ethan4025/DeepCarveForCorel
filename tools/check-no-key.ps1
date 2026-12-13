# Checks that a built program carries no download key for the private releases repo (2026-12-11: the registration setup,
# dist\DeepCarveSetup-Trial-Register.exe, is handed out at the convention and downloads only the link deepcarve.design
# gives with the trial key, so it must not hold a key anyone could take out of it).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-no-key.ps1 -Exe dist\DeepCarveSetup-Trial-Register.exe
#
# Looks through the file's bytes for each key in tools\update-key.txt and tools\setup-key.txt (the first line that is not
# empty, as tools\make-update-key.ps1 reads it): as UTF-8 text, as UTF-16 text, and as the "DCK1" form the builds embed
# (the key's UTF-8 bytes XORed with the pad of make-update-key.ps1), and for the resource name "DeepCarve.update.key".
# Prints one line and NEVER the key: "No download key in <file> (<n> keys looked for)", or "...: a download key is inside
# (<how>)" and exits 1. Without key files it says so (nothing to look for) and exits 0. -KeyFile gives other key files
# (tools\check-build.ps1 uses made-up keys).
#
# 2026-12-12 (owner: "take the GitHub update key out of the Trial edition"): every Trial file is checked, not only the
# registration setup. -Zip <payload.zip> looks through EVERY file inside the zip the same way (a setup's payload.zip is
# compressed inside the .exe, so the .exe's own bytes do not show what is in it). In a program file (.dll / .exe: "MZ")
# it also looks for the code that reads a built-in key (the classes UpdateKey and GitHubReleaseSource): a Trial build must
# not have it at all.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-no-key.ps1 -Zip src\DeepCarveSetup\payload.zip
param([string]$Exe, [string]$Zip, [string[]]$KeyFile = @())
$ErrorActionPreference = 'Stop'
if (-not $KeyFile.Count) { $KeyFile = @((Join-Path $PSScriptRoot 'update-key.txt'), (Join-Path $PSScriptRoot 'setup-key.txt')) }
# the same 32 bytes as $pad in tools\make-update-key.ps1 and src\DeepCarveForCorel\Updates\UpdateKey.cs
[byte[]]$pad = 0xB4, 0x7A, 0x4F, 0x3D, 0x7A, 0xA8, 0x34, 0xEE, 0x7E, 0xF6, 0x99, 0x9E, 0x3D, 0xD7, 0xBA, 0x07,
               0xAF, 0xA6, 0x8B, 0x60, 0xD9, 0xF2, 0xEA, 0xD7, 0xF6, 0x32, 0x54, 0xEA, 0x67, 0xF8, 0xE6, 0x9D

function Read-KeyLine([string]$file) {
  if (-not $file -or -not (Test-Path -LiteralPath $file)) { return '' }
  $line = ([IO.File]::ReadAllText($file) -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
  if ($line) { return $line.Trim() }
  return ''
}

# where $needle starts in $hay, or -1 (bytes; no text conversion, so nothing is printed or logged)
Add-Type -TypeDefinition @'
public static class DcKeyScan {
  public static int Find(byte[] hay, byte[] needle) {
    if (needle == null || needle.Length == 0 || hay == null || hay.Length < needle.Length) return -1;
    for (int i = 0; i <= hay.Length - needle.Length; i++) {
      if (hay[i] != needle[0]) continue;
      int j = 1;
      while (j < needle.Length && hay[i + j] == needle[j]) j++;
      if (j == needle.Length) return i;
    }
    return -1;
  }
}
'@

if (-not $Exe -and -not $Zip) { throw 'Give -Exe <file> or -Zip <payload.zip>.' }
# the keys, read once (never printed): their text, UTF-16 and embedded (DCK1) forms
$needles = @()
$count = 0
foreach ($file in $KeyFile) {
  $key = Read-KeyLine $file
  if (-not $key) { continue }
  $count++
  $plain = [Text.Encoding]::UTF8.GetBytes($key)
  $xored = New-Object byte[] $plain.Length
  for ($i = 0; $i -lt $plain.Length; $i++) { $xored[$i] = $plain[$i] -bxor $pad[$i % $pad.Length] }
  $name = Split-Path $file -Leaf
  $needles += , @("the key of $name as text", $plain)
  $needles += , @("the key of $name as UTF-16 text", [Text.Encoding]::Unicode.GetBytes($key))
  $needles += , @("the key of $name in the embedded (DCK1) form", $xored)
  $key = $null; $plain = $null; $xored = $null
}
$resource = [Text.Encoding]::UTF8.GetBytes('DeepCarve.update.key')
$codeNames = @('UpdateKey', 'GitHubReleaseSource') | ForEach-Object { , @($_, [Text.Encoding]::UTF8.GetBytes($_)) }

# what of the above is in these bytes (a program file is also looked at for the key-reading code)
function Find-Keys([byte[]]$bytes) {
  $hits = @()
  if ([DcKeyScan]::Find($bytes, $resource) -ge 0) { $hits += 'the resource DeepCarve.update.key' }
  foreach ($n in $needles) { if ([DcKeyScan]::Find($bytes, $n[1]) -ge 0) { $hits += $n[0] } }
  if ($bytes.Length -gt 2 -and $bytes[0] -eq 0x4D -and $bytes[1] -eq 0x5A) {
    foreach ($c in $codeNames) { if ([DcKeyScan]::Find($bytes, $c[1]) -ge 0) { $hits += "the key code ($($c[0]))" } }
  }
  return , $hits
}
$looked = if ($count -eq 0) { 'no key files to look for; the resource name and the key code are not inside' } else { "$count key$(if ($count -ne 1) { 's' }) looked for, as text, UTF-16 and the embedded form" }

if ($Zip) {
  if (-not (Test-Path -LiteralPath $Zip)) { throw "$Zip was not found." }
  Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
  $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Zip).Path)
  $bad = @(); $n = 0
  try {
    foreach ($entry in $archive.Entries) {
      if (-not $entry.Name) { continue }
      $n++
      $ms = New-Object IO.MemoryStream
      $s = $entry.Open(); try { $s.CopyTo($ms) } finally { $s.Dispose() }
      $hits = Find-Keys $ms.ToArray()
      if ($hits.Count) { $bad += "$($entry.FullName) ($($hits -join '; '))" }
    }
  } finally { $archive.Dispose() }
  $leaf = Split-Path $Zip -Leaf
  if ($bad.Count) { "$($leaf): a download key is inside $($bad -join ', '). Do not hand it out."; exit 1 }
  "No download key in any of the $n files in $leaf ($looked)"
  exit 0
}

if (-not (Test-Path -LiteralPath $Exe)) { throw "$Exe was not found." }
$found = Find-Keys ([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Exe).Path))
$leaf = Split-Path $Exe -Leaf
if ($found.Count) { "$($leaf): a download key is inside ($($found -join '; ')). Do not hand it out."; exit 1 }
"No download key in $leaf ($looked)"
exit 0
