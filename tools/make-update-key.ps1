# Turns the owner's read-only key for the private releases repo (tools\update-key.txt, never in git) into
# src\DeepCarveForCorel\obj\update.key, which the add-on build embeds as the resource "DeepCarve.update.key"
# (owner, 2026-12-09: "Can we set up a password for it? I do not want to make it public").
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-update-key.ps1
#
# The file is "DCK1" and the key's UTF-8 bytes XORed with the 32-byte pad below (the same pad as
# src\DeepCarveForCorel\Updates\UpdateKey.cs: change both together). This is light obfuscation only (docs\Updates.md).
# Without tools\update-key.txt the old obj\update.key is removed, so the copy is built without a key and updates are off.
# Prints only "Update key: embedded" or "Update key: not found, updates will be off". Never prints the key.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-update-key.ps1 -Setup
#
# The key of the small setup for the website (2026-12-10), into src\DeepCarveSetup\obj\setup.key. That setup is a public
# file, so its key can be taken out of it by anyone. It gets a key of its own, tools\setup-key.txt (a second read-only
# key for the same releases repo, never in git): when that one leaks it can be revoked on GitHub and a new small setup
# put on the website, and no installed add-on notices. Without tools\setup-key.txt the add-on's key is used, which is
# fine for a test on your own PC and not for the website: revoking it would stop the updates of every installed add-on.
# Prints only one of:
#   Setup key: its own key embedded
#   Setup key: the add-on's update key embedded (no key of its own)
#   Setup key: not found, the small setup cannot download
# (-KeyFile, -FallbackFile and -Out give other files; tools\check-build.ps1 uses them with made-up keys.)
param([switch]$Setup, [string]$KeyFile = '', [string]$FallbackFile = '', [string]$Out = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $KeyFile) { $KeyFile = Join-Path $PSScriptRoot $(if ($Setup) { 'setup-key.txt' } else { 'update-key.txt' }) }
if ($Setup -and -not $FallbackFile) { $FallbackFile = Join-Path $PSScriptRoot 'update-key.txt' }
if (-not $Out) { $Out = Join-Path $root $(if ($Setup) { 'src\DeepCarveSetup\obj\setup.key' } else { 'src\DeepCarveForCorel\obj\update.key' }) }
[byte[]]$pad = 0xB4, 0x7A, 0x4F, 0x3D, 0x7A, 0xA8, 0x34, 0xEE, 0x7E, 0xF6, 0x99, 0x9E, 0x3D, 0xD7, 0xBA, 0x07,
               0xAF, 0xA6, 0x8B, 0x60, 0xD9, 0xF2, 0xEA, 0xD7, 0xF6, 0x32, 0x54, 0xEA, 0x67, 0xF8, 0xE6, 0x9D

# the first line of a key file that is not empty, or ''
function Read-KeyLine([string]$file) {
  if (-not $file -or -not (Test-Path -LiteralPath $file)) { return '' }
  $line = ([IO.File]::ReadAllText($file) -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
  if ($line) { return $line.Trim() }
  return ''
}

$key = Read-KeyLine $KeyFile
$own = $true
if ($Setup) {
  $other = Read-KeyLine $FallbackFile
  if (-not $key) { $key = $other; $own = $false }
  elseif ($key -ceq $other) { $own = $false }      # the same key saved twice is not a key of its own
  $other = $null
}
if (-not $key) {
  if (Test-Path -LiteralPath $Out) { Remove-Item -LiteralPath $Out -Force }
  if ($Setup) { 'Setup key: not found, the small setup cannot download' } else { 'Update key: not found, updates will be off' }
  return
}
$plain = [Text.Encoding]::UTF8.GetBytes($key)
$data = New-Object byte[] (4 + $plain.Length)
[Text.Encoding]::ASCII.GetBytes('DCK1').CopyTo($data, 0)
for ($i = 0; $i -lt $plain.Length; $i++) { $data[4 + $i] = $plain[$i] -bxor $pad[$i % $pad.Length] }
New-Item -ItemType Directory -Force (Split-Path $Out -Parent) | Out-Null
[IO.File]::WriteAllBytes($Out, $data)
$key = $null; $plain = $null
if (-not $Setup) { 'Update key: embedded' }
elseif ($own) { 'Setup key: its own key embedded' }
else { "Setup key: the add-on's update key embedded (no key of its own)" }
