# Switch only between these two known, verified sets of local art assets.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Install','Restore')][string]$Mode)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$files = @(
    [pscustomobject]@{
        Name='decorations_2_3.ttpf'
        Stock='5C622D5A00F0F84125EDC3C84061A4F97D57DD695EC6A286657F7135445CB3C6'
        Logo='D08EFBCB10CB0CBBD4B7900A0CB651F98DCCBD111610D159059E9D272581CA3D'
    }
    [pscustomobject]@{
        Name='decorations_3_3.ttpf'
        Stock='AEABD38813F8AF5582AAD43E84B0A0262EF187D03115483764433AD5B1F848DF'
        Logo='9CC1530C5816DA1261E522D085EF811D04A2B833B3A45284CE4B53C635830266'
    }
)
function Assert-GameClosed {
    if (Get-Process -Name 'vodka','game_scarlett_master' -ErrorAction SilentlyContinue) {
        throw 'Close VODKA and GTA VI first. No files can be switched during play.'
    }
}
function Get-PrintHash([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing linked file $Path" }
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}
$root = Split-Path -Parent $PSScriptRoot
$liveDir = Join-Path $root 'data\ttdb\peds'
$backupDir = Join-Path $PSScriptRoot 'original'
$modDir = Join-Path $PSScriptRoot 'replacement'
$installing = $Mode -eq 'Install'
$sourceDir = if ($installing) { $modDir } else { $backupDir }
$destDir = if ($installing) { $backupDir } else { $modDir }
Assert-GameClosed
foreach ($dir in @($liveDir,$PSScriptRoot,$backupDir,$modDir)) {
    if (Test-Path -LiteralPath $dir) {
        if ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing a linked folder $dir"
        }
    }
}
$plan = @()
foreach ($pair in $files) {
    $live = Join-Path $liveDir $pair.Name
    $src = Join-Path $sourceDir $pair.Name
    $dst = Join-Path $destDir $pair.Name
    $before = if ($installing) { $pair.Stock } else { $pair.Logo }
    $after = if ($installing) { $pair.Logo } else { $pair.Stock }
    $hash = Get-PrintHash $live
    if ($hash -eq $after) {
        if ((Get-PrintHash $dst) -ne $before) { throw "Backup mismatch for $live" }
        Write-Output "Already in the requested state with a verified backup  $($pair.Name)"
        continue
    }
    if ($hash -ne $before) { throw "This pack has changed since the mod was built. Leaving $live alone." }
    if ((Get-PrintHash $src) -ne $after) { throw "Wrong file in $sourceDir for $($pair.Name)" }
    if (Test-Path -LiteralPath $dst) { throw "There is already a file at $dst. Refusing to overwrite it." }
    $plan += [pscustomobject]@{ Live=$live; Source=$src; Backup=$dst; Before=$before; After=$after }
}
[void][IO.Directory]::CreateDirectory($destDir)
$done = @()
try {
    foreach ($job in $plan) {
        Assert-GameClosed
        [IO.File]::Replace($job.Source,$job.Live,$job.Backup)
        $done = @($job) + $done
        if ((Get-PrintHash $job.Live) -ne $job.After -or (Get-PrintHash $job.Backup) -ne $job.Before) {
            throw "Failed post-install verification for $($job.Live)"
        }
        Write-Output "Verified $($job.Live) and $($job.Backup)"
    }
} catch {
    $problem=$_
    foreach ($job in $done) {
        if ((Get-PrintHash $job.Backup) -eq $job.Before -and !(Test-Path -LiteralPath $job.Source)) {
            [IO.File]::Replace($job.Backup,$job.Live,$job.Source)
            if ((Get-PrintHash $job.Live) -ne $job.Before) { throw "Could not verify rollback for $($job.Live)" }
        }
    }
    throw $problem
}
Write-Output "TOOL wardrobe $Mode complete."
