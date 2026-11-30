<#
  Checks verify-restore.ps1 itself against a scratch server: a good backup passes; a tampered file and a wrong row
  count both fail. Uses copies in a temporary folder; never touches the original backup or Neon.
  Environment: CHILDGUARD_RESTORE_CONNECTION (local scratch server).
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$BackupFile)
$ErrorActionPreference = 'Stop'
$verify = Join-Path $PSScriptRoot 'verify-restore.ps1'
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('cg-vr-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $work | Out-Null
$failures = @()

function Copy-Backup([string]$Name) {
    $target = Join-Path $work "$Name.dump"
    Copy-Item $BackupFile $target
    Copy-Item "$BackupFile.sha256" "$target.sha256"
    Copy-Item "$BackupFile.counts.txt" "$target.counts.txt"
    $target
}
function Assert-Fails([string]$Case, [string]$File, [string]$Expected) {
    try { & $verify -BackupFile $File *> $null; $script:failures += "$Case passed but should fail" }
    catch {
        if ($_.Exception.Message -notmatch $Expected) { $script:failures += "$Case failed for the wrong reason: $($_.Exception.Message)" }
        else { Write-Host "ok  $Case is rejected" }
    }
}

try {
    try { & $verify -BackupFile (Copy-Backup 'good') *> $null; Write-Host 'ok  good backup verifies' }
    catch { $failures += "good backup failed: $($_.Exception.Message)" }

    $tampered = Copy-Backup 'tampered'
    Add-Content -Path $tampered -Value 'x'
    Assert-Fails 'tampered file' $tampered 'Checksum mismatch'

    $counts = Copy-Backup 'counts'
    $lines = Get-Content "$counts.counts.txt"
    $lines = $lines | ForEach-Object { if ($_ -match '^Students=(\d+)$') { "Students=$([int]$Matches[1] + 1)" } else { $_ } }
    $lines | Set-Content -Encoding utf8 "$counts.counts.txt"
    Assert-Fails 'wrong row count' $counts 'Restore verification FAILED'
}
finally { Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue }

if ($failures) { throw ("verify-restore checks FAILED:`n  " + ($failures -join "`n  ")) }
Write-Host 'All verify-restore checks passed.'
