#requires -Version 7.2
param([Parameter(Mandatory)][string]$Archive,[Parameter(Mandatory)][string]$Out,
      [Parameter(Mandatory)][ValidateSet('baseline','human','robot')][string]$Arm,
      [switch]$Full,[switch]$Planner)
$ErrorActionPreference='Stop'
$dir=(New-Item -ItemType Directory -Path $Out).FullName
$archiveHash=(Get-FileHash -LiteralPath $Archive).Hash
$old=$Arm -eq 'baseline'
if($old -ne ($archiveHash -eq '590CB9B148C3E53849FF7BF0C184EB34E533F1BBFA936FB541799290FBE32E46')){throw 'Check baseline archive'}
$zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path $Archive).Path)
try{[IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('DeskPilot.dll'),"$dir/DeskPilot.dll")}finally{$zip.Dispose()}
Copy-Item "$PSScriptRoot/../tests/DetourSession.cs" "$dir"
$constants=if($old){'LEGACY89'}else{'CURRENT'}
@"
<Project Sdk="Microsoft.NET.Sdk">
 <PropertyGroup>
  <OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework>
  <AssemblyName>DeskPilot.Tests</AssemblyName><UseWindowsForms>true</UseWindowsForms>
  <UseWPF>true</UseWPF><PlatformTarget>x64</PlatformTarget><Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings><NuGetAudit>false</NuGetAudit>
  <DefineConstants>$constants</DefineConstants>
 </PropertyGroup>
 <ItemGroup><Reference Include="DeskPilot"><HintPath>DeskPilot.dll</HintPath></Reference></ItemGroup>
</Project>
"@ | Set-Content "$dir/Trial.csproj" -Encoding utf8
'return await DetourSession.Run(args[0],args[1]=="full",args[2]=="planner");' |Set-Content "$dir/Program.cs"
dotnet build "$dir/Trial.csproj" -c Release > "$dir/build.log"
if($LASTEXITCODE){Get-Content "$dir/build.log" -Last 10;throw 'Build failed'}
$bin="$dir/bin/Release/net10.0-windows"
if((Get-FileHash "$bin/DeskPilot.dll").Hash -ne (Get-FileHash "$dir/DeskPilot.dll").Hash){throw 'Binary mismatch'}
$length=if($Full){'full'}else{'pilot'}
$run=if($Planner){'planner'}else{'local'}
$start=[DateTime]::UtcNow
@{archive=$archiveHash;dll=(Get-FileHash "$bin/DeskPilot.dll").Hash;arm=$Arm;duration=$length;inference=$run;utc=$start.ToString('o')} |ConvertTo-Json |Set-Content "$dir/config.json"
$info=[Diagnostics.ProcessStartInfo]::new('node')
$info.UseShellExecute=$false
$info.CreateNoWindow=$true
$info.RedirectStandardOutput=$true
$info.RedirectStandardError=$true
foreach($x in @("$PSScriptRoot/detour.cjs","$bin/DeskPilot.Tests.exe",$Arm,$length,$run)){$info.ArgumentList.Add($x)}
$job=[Diagnostics.Process]::Start($info)
try{
 $errors=$job.StandardError.ReadToEndAsync()
 $file=[IO.StreamWriter]::new("$dir/events.jsonl",$false)
 try{
  while($null -ne ($line=$job.StandardOutput.ReadLine())){$file.WriteLine($line);$file.Flush()}
 }finally{$file.Dispose()}
 $job.WaitForExit()
 $errors.GetAwaiter().GetResult() | Set-Content "$dir/events.err"
 if($job.ExitCode){Get-Content "$dir/events.err" -First 10;throw "Failed $Arm"}
 $seconds=([DateTime]::UtcNow-$start).TotalSeconds
 Write-Output "$Arm finished in $seconds s"
}finally{$job.Dispose()}
