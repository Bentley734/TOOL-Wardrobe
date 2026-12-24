# Stock means the state immediately before this collection, including the first TOOL mod.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Install','Restore')][string]$Mode)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-GameClosed {
    if (Get-Process -Name 'vodka','game_scarlett_master' -ErrorAction SilentlyContinue) {
        throw 'Close VODKA and GTA VI before switching the TOOL collection.'
    }
}
function Assert-RegularPath([string]$Path, [bool]$Folder) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Refusing a linked path $Path"
    }
    if ($item.PSIsContainer -ne $Folder) { throw "Unexpected file or directory at $Path" }
}
function Get-PrintHash([string]$Path) {
    Assert-RegularPath $Path $false
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}
function Assert-BackupAvailable([string]$Path) {
    if (Test-Path -LiteralPath $Path) { throw "Refusing to overwrite an existing backup at $Path" }
}

function Invoke-CollectionSwitch {
    $wardrobe = Split-Path -Parent $PSScriptRoot
    $root = Split-Path -Parent $wardrobe
    $data = Join-Path $root 'data'
    $ttdb = Join-Path $data 'ttdb'
    $liveDir = Join-Path $ttdb 'peds'
    $previousDir = Join-Path $PSScriptRoot 'original'
    $collectionDir = Join-Path $PSScriptRoot 'replacement'
    $manifest = Join-Path $PSScriptRoot 'hashes.csv'
    $installing = $Mode -eq 'Install'
    $sourceDir = if ($installing) { $collectionDir } else { $previousDir }
    $backupDir = if ($installing) { $previousDir } else { $collectionDir }

    Assert-GameClosed
    foreach ($dir in @($root,$wardrobe,$PSScriptRoot,$data,$ttdb,$liveDir)) {
        Assert-RegularPath $dir $true
    }
    foreach ($dir in @($sourceDir,$backupDir)) {
        if (Test-Path -LiteralPath $dir) { Assert-RegularPath $dir $true }
    }
    Assert-RegularPath $manifest $false
    $pairs = @(Import-Csv -LiteralPath $manifest)
    if ($pairs.Count -ne 4) { throw 'hashes.csv must list exactly four decoration packs.' }
    $plan = @()
    foreach ($index in 0..3) {
        # File paths are built only from these four fixed names.
        $name = "decorations_${index}_3.ttpf"
        $matchRows = @($pairs | Where-Object { $_.Name -ceq $name })
        if ($matchRows.Count -ne 1) { throw "Expected exactly one hashes.csv entry for $name" }
        $pair = $matchRows[0]
        if ($pair.Stock -notmatch '\A[0-9A-Fa-f]{64}\z' -or
            $pair.Logo -notmatch '\A[0-9A-Fa-f]{64}\z' -or $pair.Stock -eq $pair.Logo) {
            throw "Expected two distinct SHA-256 hashes for $name"
        }
        $live = Join-Path $liveDir $name
        $source = Join-Path $sourceDir $name
        $backup = Join-Path $backupDir $name
        $before = if ($installing) { $pair.Stock } else { $pair.Logo }
        $after = if ($installing) { $pair.Logo } else { $pair.Stock }
        $hash = Get-PrintHash $live
        if ($hash -eq $after) {
            if ((Get-PrintHash $backup) -ne $before) { throw "Incorrect backup for $name" }
            Write-Output "Already in the requested state with a verified backup  $name"
            continue
        }
        if ($hash -ne $before) { throw "Unrecognized version of $live. No packs were switched." }
        if ((Get-PrintHash $source) -ne $after) { throw "Wrong SHA-256 hash for $source" }
        Assert-BackupAvailable $backup
        $plan += [pscustomobject]@{
            Live=$live; Source=$source; Backup=$backup; Before=$before; After=$after
        }
    }
    if ($plan.Count -eq 0) { return }

    [void][IO.Directory]::CreateDirectory($backupDir)
    Assert-RegularPath $backupDir $true
    $done = @()
    try {
        foreach ($job in $plan) {
            Assert-RegularPath $job.Live $false
            Assert-RegularPath $job.Source $false
            Assert-BackupAvailable $job.Backup
            Assert-GameClosed
            [IO.File]::Replace($job.Source,$job.Live,$job.Backup)
            $done = @($job) + $done
            if ((Get-PrintHash $job.Live) -ne $job.After -or
                (Get-PrintHash $job.Backup) -ne $job.Before) {
                throw "Verification failed after switching $($job.Live)"
            }
            Write-Output "Verified $($job.Live) and $($job.Backup)"
        }
    } catch {
        $problem = $_
        foreach ($job in $done) {
            try {
                if ((Get-PrintHash $job.Backup) -ne $job.Before) { throw 'Incorrect backup hash.' }
                Assert-RegularPath $job.Live $false
                Assert-BackupAvailable $job.Source
                Assert-GameClosed
                [IO.File]::Replace($job.Backup,$job.Live,$job.Source)
                if ((Get-PrintHash $job.Live) -ne $job.Before -or
                    (Get-PrintHash $job.Source) -ne $job.After) { throw 'Rollback verification failed.' }
                Write-Output "Rolled back $($job.Live)"
            } catch {
                Write-Warning "Could not confirm rollback of $($job.Live). $($_.Exception.Message)"
            }
        }
        throw $problem
    }
}

# Keep simultaneous clicks from competing for the same backup paths.
$gate = [Threading.Mutex]::new($false,'Local\TOOL-Wardrobe-Collection')
$held = $false
try {
    try { $held = $gate.WaitOne(0) } catch [Threading.AbandonedMutexException] { $held = $true }
    if (!$held) { throw 'Another TOOL collection switch is already running.' }
    Invoke-CollectionSwitch
    Write-Output "TOOL collection $Mode complete."
} finally {
    if ($held) { $gate.ReleaseMutex() }
    $gate.Dispose()
}
