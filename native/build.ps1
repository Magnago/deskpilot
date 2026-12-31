$ErrorActionPreference='Stop'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$install = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $install) { throw "Install MSVC x64 and Windows SDK with C++/WinRT." }
& (Join-Path $install 'Common7\Tools\Launch-VsDevShell.ps1') -SkipAutomaticLocation -Arch amd64 -HostArch amd64
$out = Join-Path $PSScriptRoot 'obj'
New-Item -Path $out -ItemType Directory -Force | Out-Null
Push-Location $out
try {
    & cl.exe /nologo /std:c++20 /O2 /EHsc /MT /LD /permissive- /W3 /Fe:DeskCapture.dll ..\Capture.cpp ..\Glass.cpp /link windowsapp.lib coremessaging.lib d3d11.lib dwmapi.lib runtimeobject.lib user32.lib /DYNAMICBASE /NXCOMPAT
    if ($LASTEXITCODE) {throw 'DeskCapture build failed'}
} finally {Pop-Location}
