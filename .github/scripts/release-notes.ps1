# Writes the release notes for one version: a downloads table, then that version's CHANGELOG section.
param([Parameter(Mandatory)][string]$Version, [Parameter(Mandatory)][string]$Out)

$lines = Get-Content CHANGELOG.md
$start = -1; $end = $lines.Count
for ($i = 0; $i -lt $lines.Count; $i++) {
  if ($lines[$i] -match '^## \[(.+?)\]') {
    if ($start -ge 0) { $end = $i; break }
    if ($Matches[1] -eq $Version) { $start = $i + 1 }
  }
}
if ($start -lt 0) { throw "CHANGELOG.md has no section for $Version" }
$section = ($lines[$start..($end - 1)] -join "`n").Trim()

$link = ($lines | Where-Object { $_ -match "^\[$([regex]::Escape($Version))\]: (.+)$" } | Select-Object -First 1)
$compare = if ($link -match '^\[.+?\]: (.+)$') { $Matches[1] } else { '' }
$repo = $env:GITHUB_REPOSITORY

$notes = @"
## Downloads

| File | Description |
|---|---|
| **WheelDesk.exe** | The app. Download and run it; no installer and no .NET needed. |
| **WheelDesk-win-x64.zip** | The same exe with the README and license. |
| **SHA256SUMS.txt** | SHA-256 checksums for verifying the downloads. |

Requires Windows 10 or 11 (x64). Put the MOZA R3 in PC mode (hold S1 + S2). Windows SmartScreen may warn because the exe isn't code-signed: choose **More info › Run anyway**.

## What's changed

$section

---
**Full changelog:** $(if ($compare) { "[$($compare -replace '^https://github.com/[^/]+/[^/]+/', '')]($compare) · " })[CHANGELOG.md](https://github.com/$repo/blob/main/CHANGELOG.md)
"@
Set-Content -Path $Out -Value $notes -Encoding utf8
