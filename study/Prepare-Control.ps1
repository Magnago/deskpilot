#requires -Version 7.2
# Build the archived 8.9.0 controller and its original Continuity-1 harness.
# No visible input, model calls or changes to the original archive.
param(
    [string]$Archive = (Join-Path $PSScriptRoot '..\release\source-8.9.0.zip'),
    [Parameter(Mandatory)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$expected = 'FBF581F0349ABF00361B958336A9163B5D0FD5FF2A21BAA67C09A0E67F53A42C'
if ((Get-FileHash -LiteralPath $Archive).Hash -ne $expected) {throw 'Unexpected baseline archive.'}
if (Test-Path -LiteralPath $OutputDirectory) {throw 'Choose a fresh output folder.'}
$base = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
Expand-Archive -LiteralPath $Archive -DestinationPath $base
$zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
$hash = [System.Security.Cryptography.SHA256]::Create()
try {
    $count = 0
    foreach ($item in $zip.Entries) {
        if ($item.FullName -notmatch '^src[\\/]') {continue}
        $stream = $item.Open()
        try {$digest = [Convert]::ToHexString($hash.ComputeHash($stream))}
        finally {$stream.Dispose()}
        if ((Get-FileHash -LiteralPath (Join-Path $base $item.FullName)).Hash -ne $digest) {
            throw "Unexpected change in $($item.FullName)"
        }
        $count++
    }
    if ($count -ne 46) {throw 'Source inventory mismatch.'}
    Write-Output "Verified all $count original source files."
} finally {
    $zip.Dispose()
    $hash.Dispose()
}
if ((Get-FileHash -LiteralPath "$PSScriptRoot\ContinuityLab.html").Hash -ne (Get-FileHash -LiteralPath "$base\study\ContinuityLab.html").Hash) {
    throw 'Continuity fixtures differ.'
}
dotnet build "$base\tests\DeskPilot.Tests.csproj" -c Release --nologo
if ($LASTEXITCODE) {throw 'Failed to compile the control.'}
