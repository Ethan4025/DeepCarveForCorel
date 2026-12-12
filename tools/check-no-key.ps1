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
param([Parameter(Mandatory = $true)][string]$Exe, [string[]]$KeyFile = @())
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

if (-not (Test-Path -LiteralPath $Exe)) { throw "$Exe was not found." }
$bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Exe).Path)
$found = @()
if ([DcKeyScan]::Find($bytes, [Text.Encoding]::UTF8.GetBytes('DeepCarve.update.key')) -ge 0) { $found += 'the resource DeepCarve.update.key' }
$count = 0
foreach ($file in $KeyFile) {
  $key = Read-KeyLine $file
  if (-not $key) { continue }
  $count++
  $plain = [Text.Encoding]::UTF8.GetBytes($key)
  $xored = New-Object byte[] $plain.Length
  for ($i = 0; $i -lt $plain.Length; $i++) { $xored[$i] = $plain[$i] -bxor $pad[$i % $pad.Length] }
  $name = Split-Path $file -Leaf
  if ([DcKeyScan]::Find($bytes, $plain) -ge 0) { $found += "the key of $name as text" }
  if ([DcKeyScan]::Find($bytes, [Text.Encoding]::Unicode.GetBytes($key)) -ge 0) { $found += "the key of $name as UTF-16 text" }
  if ([DcKeyScan]::Find($bytes, $xored) -ge 0) { $found += "the key of $name in the embedded (DCK1) form" }
  $key = $null; $plain = $null; $xored = $null
}
$leaf = Split-Path $Exe -Leaf
if ($found.Count) { "$($leaf): a download key is inside ($($found -join '; ')). Do not hand it out."; exit 1 }
if ($count -eq 0) { "No download key in $leaf (no key files to look for; the resource name is not inside)"; exit 0 }
"No download key in $leaf ($count key$(if ($count -ne 1) { 's' }) looked for, as text, UTF-16 and the embedded form)"
exit 0
