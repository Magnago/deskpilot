#requires -Version 7.2
# Build from clean source, run offline checks and verify the two archives.
# Does not start live input or invoke a planner. Use a new output folder per run.
param([string]$OutputDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$version = ([xml](Get-Content -Raw -LiteralPath "$root\src\DeskPilot.csproj")).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') { throw 'Unexpected version' }
if (!$OutputDirectory) { $OutputDirectory = "$root\release\build-$version" }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Select an unused output directory.' }
$out = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$binary = "$out\DeskPilot-$version"
$sourceZip = "$out\source-$version.zip"
$binaryZip = "$out\DeskPilot-$version-Windows-x64.zip"
$checks = (New-Item -ItemType Directory -Path "$out\checks").FullName
$src = "$out\extracted"

function Write-VerifiedArchive([string]$Base, [string[]]$Members, [string]$Archive) {
    $zip = [IO.Compression.ZipFile]::Open($Archive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($member in ($Members | Sort-Object)) {
            $entry = $zip.CreateEntry($member.Replace('\','/'))
            $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $source = [IO.File]::OpenRead((Join-Path $Base $member))
            try {
                $target = $entry.Open()
                try { $source.CopyTo($target) } finally { $target.Dispose() }
            } finally { $source.Dispose() }
        }
    } finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        if ($zip.Entries.Count -ne $Members.Count) { throw 'Archive size mismatch' }
        foreach ($member in $Members) {
            $stream = $zip.GetEntry($member.Replace('\','/')).Open()
            try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($actual -ne (Get-FileHash -LiteralPath (Join-Path $Base $member)).Hash) { throw "Archive mismatch $member" }
        }
    } finally { $zip.Dispose() }
    Write-Output "Verified $($Members.Count) entries in $Archive"
}

function Invoke-BuildCheck([string]$Name,[string]$Program,[string[]]$Options) {
    $log = "$checks\$Name.log"
    & $Program @Options *> $log
    if ($LASTEXITCODE) { Get-Content -LiteralPath $log -Tail 14; throw "$Name failed" }
    Write-Output "$Name passed"
}

$files = @('README.md','CHANGELOG.md','CONTRIBUTING.md','SECURITY.md','LICENSE','docs/START-HERE.txt','docs/VALIDATION.md','docs/ROADMAP.md','build.ps1','src/DeskPilot.csproj','src/DeskPilot.ico',
           'tests/DeskPilot.Tests.csproj','native/Capture.cpp','native/Glass.cpp','native/build.ps1',
           'study/letter_pairs/counts.json','study/letter_pairs/aggregate.py','study/letter_pairs/generate.py')
foreach ($dir in 'src','tests') {
    $files += @(Get-ChildItem -File -LiteralPath "$root\$dir" -Filter '*.cs' | ForEach-Object { "$dir/$($_.Name)" })
}
foreach ($name in 'DeskLab.html','TabReviewLab.html','TAB-REVIEW.md','tab_benchmark.py','ContinuityLab.html','ContinuityReport.html','SessionLab.html','CIRCUIT.md','WORKFLOWS.md','CONTINUITY.md','DEMO.md','Prepare-Control.ps1','Quick-Check.ps1','DEVICE.md','PROTOCOL.md','OBSERVER.md','WHOLE-SESSION.md',
                  'frame_typing.cjs','inline.cjs','reading.cjs','scan_route.cjs','compare_route.cjs','form_response.cjs','Run-Detour.ps1','detour.cjs','word_target.cjs','transfer_route.cjs','reference_route.cjs','capture_edges.cjs','browser_grip.cjs','review_board.cjs','paired_session.py','test_paired_session.py','transition_audit.py','test_transition_audit.py','score_gate.py','test_score_gate.py','compare.py','test_compare.py','whole_session.py','test_whole_session.py','circuit_report.py',
                  'test_circuit_report.py','continuity_report.py','test_continuity_report.py','ratings.csv','sessions.csv') {
    # Never distribute populated study registers.
    if ($name.EndsWith('.csv') -and @(Get-Content -LiteralPath "$root\study\$name").Count -ne 1) {
        throw 'Only empty register templates may be packaged.'
    }
    $files += "study/$name"
}
Write-VerifiedArchive $root $files $sourceZip
Expand-Archive -LiteralPath $sourceZip -DestinationPath $src
Push-Location -LiteralPath $src
try {
    Invoke-BuildCheck 'build' 'dotnet' @('build','tests/DeskPilot.Tests.csproj','-c','Release','--nologo')
    $test = "$src\tests\bin\Release\net10.0-windows"
    $exe = "$test\DeskPilot.Tests.exe"
    Invoke-BuildCheck 'offline' $exe @()
    foreach ($mode in 'attention','model','settings') {
        Invoke-BuildCheck $mode $exe @("--$mode-check")
    }
    Invoke-BuildCheck 'study' 'python' @('-B','-m','unittest','discover','-s','study')
    Invoke-BuildCheck 'publish' 'dotnet' @('publish','src/DeskPilot.csproj','-c','Release','--no-restore','--nologo','-o',$binary)
    foreach ($file in 'DeskPilot.dll','DeskCapture.dll') {
        if ((Get-FileHash -LiteralPath "$test\$file").Hash -ne (Get-FileHash -LiteralPath "$binary\$file").Hash) {
            throw "Release differs from tested binary $file"
        }
    }
    Copy-Item -LiteralPath "$src\LICENSE" -Destination $binary
    Copy-Item -LiteralPath "$src\docs\START-HERE.txt" -Destination $binary
    Copy-Item -LiteralPath "$src\study\DEMO.md" -Destination $binary
    Copy-Item -LiteralPath "$src\study\CONTINUITY.md" -Destination $binary
    Copy-Item -LiteralPath "$src\study\CIRCUIT.md" -Destination $binary
    Copy-Item -LiteralPath "$src\study\WORKFLOWS.md" -Destination $binary
    Copy-Item -LiteralPath "$src\study\DEVICE.md" -Destination $binary
    $members = @(Get-ChildItem -File -LiteralPath $binary | Select-Object -ExpandProperty Name)
    Write-VerifiedArchive $binary $members $binaryZip
    Get-FileHash -LiteralPath $sourceZip,$binaryZip | ForEach-Object {
        "$($_.Hash)  $([IO.Path]::GetFileName($_.Path))"
    } | Set-Content -LiteralPath "$out\SHA256SUMS.txt" -Encoding utf8
} finally { Pop-Location }
