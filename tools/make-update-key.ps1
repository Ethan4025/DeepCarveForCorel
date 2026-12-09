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
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$keyFile = Join-Path $PSScriptRoot 'update-key.txt'
$objDir = Join-Path $root 'src\DeepCarveForCorel\obj'
$out = Join-Path $objDir 'update.key'
[byte[]]$pad = 0xB4, 0x7A, 0x4F, 0x3D, 0x7A, 0xA8, 0x34, 0xEE, 0x7E, 0xF6, 0x99, 0x9E, 0x3D, 0xD7, 0xBA, 0x07,
               0xAF, 0xA6, 0x8B, 0x60, 0xD9, 0xF2, 0xEA, 0xD7, 0xF6, 0x32, 0x54, 0xEA, 0x67, 0xF8, 0xE6, 0x9D

$key = ''
if (Test-Path -LiteralPath $keyFile) {
  $key = ([IO.File]::ReadAllText($keyFile) -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
  if ($key) { $key = $key.Trim() }
}
if (-not $key) {
  if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Force }
  'Update key: not found, updates will be off'
  return
}
$plain = [Text.Encoding]::UTF8.GetBytes($key)
$data = New-Object byte[] (4 + $plain.Length)
[Text.Encoding]::ASCII.GetBytes('DCK1').CopyTo($data, 0)
for ($i = 0; $i -lt $plain.Length; $i++) { $data[4 + $i] = $plain[$i] -bxor $pad[$i % $pad.Length] }
New-Item -ItemType Directory -Force $objDir | Out-Null
[IO.File]::WriteAllBytes($out, $data)
$key = $null; $plain = $null
'Update key: embedded'
