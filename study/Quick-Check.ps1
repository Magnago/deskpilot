#requires -Version 7.2
# Local regression loop. Desktop use is opt-in. No real model or planner calls.
[CmdletBinding()]
param(
    [ValidateSet('None','Forms','Rhythm','Cadence','Tempo','Refocus','Boundaries','Recovery','Delivery','Document','Workflow','Paste')]
    [string]$Focus='None',
    [string]$OutputDirectory,
    [switch]$Restore
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory=Join-Path $root ("release\quick-checks\"+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (Test-Path -LiteralPath $OutputDirectory) {throw 'Use a new output directory to preserve earlier attempts.'}
$out=(New-Item -ItemType Directory -Path $OutputDirectory).FullName
$clock=[Diagnostics.Stopwatch]::StartNew()
function Invoke-LocalCheck([string]$Name,[string]$Exe,[string[]]$Arguments) {
    $log=Join-Path $out "$Name.log"
    $timer=[Diagnostics.Stopwatch]::StartNew()
    & $Exe @Arguments *> $log
    $rc=$LASTEXITCODE
    $line='{0} {1:F3}s exit {2}' -f $Name,$timer.Elapsed.TotalSeconds,$rc
    $line | Tee-Object -FilePath "$out\summary.txt" -Append
    if ($rc -ne 0) {
        Get-Content -LiteralPath $log -Tail 10
        throw "$Name stopped. See $log"
    }
}
function Assert-AvailableDesktop {
    if (Get-Process -Name DeskPilot.Tests -ErrorAction SilentlyContinue) {
        throw 'A controller test is already running. No new desktop trial was started.'
    }
}
Push-Location $root
try {
    if ($Focus -ne 'None') {Assert-AvailableDesktop}
    $build=@('build','tests/DeskPilot.Tests.csproj','-c','Release','--nologo')
    if (!$Restore -and (Test-Path 'tests\obj\project.assets.json') -and (Test-Path 'src\obj\project.assets.json')) {
        $build+='--no-restore'
    }
    Invoke-LocalCheck 'build' 'dotnet' $build
    $dir='tests\bin\Release\net10.0-windows'
    $test=(Resolve-Path "$dir\DeskPilot.Tests.exe").Path
    Get-FileHash -LiteralPath "$dir\DeskPilot.dll","$dir\DeskPilot.Tests.dll" | ForEach-Object {
        "$($_.Hash)  $([IO.Path]::GetFileName($_.Path))"
    } | Set-Content "$out\SHA256SUMS.txt" -Encoding utf8
    Invoke-LocalCheck 'offline' $test @()
    Invoke-LocalCheck 'analysis' 'python' @('-B','-m','unittest','discover','-s','study')
    if ($Focus -ne 'None') {
        Assert-AvailableDesktop
        $mode=$Focus.ToLowerInvariant()
        if ($Focus -in 'Forms','Rhythm','Cadence','Tempo','Refocus','Boundaries','Recovery') {
            Invoke-LocalCheck $mode $test @('--browser-check',$mode)
        } else {
            $human=@("--$mode-check")
            if ($Focus -eq 'Delivery') {$human+='human'}
            Invoke-LocalCheck "$mode-human" $test $human
            Assert-AvailableDesktop
            Invoke-LocalCheck "$mode-robot" $test @("--$mode-check",'robot')
        }
    }
    ('Total {0:F3}s' -f $clock.Elapsed.TotalSeconds) | Tee-Object -FilePath "$out\summary.txt" -Append
    "Local checks passed. Evidence in $out"
    'This is a development check. It does not establish an independent score or long-session performance.'
} finally {Pop-Location}
