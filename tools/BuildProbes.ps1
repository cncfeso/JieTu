$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$area = Join-Path $project 'bin'
New-Item -ItemType Directory -Force -Path $area | Out-Null
$compiler = (Get-ChildItem -Path "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$lib = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
$refs = @("mscorlib","System","System.Core","System.Xaml","WindowsBase","PresentationCore","PresentationFramework","UIAutomationProvider","UIAutomationTypes") | ForEach-Object {"/r:"+(Join-Path $lib ("$_.dll"))}
$opts = @('/nostdlib+','/noconfig','/nologo','/optimize+','/checked-','/deterministic+','/utf8output','/langversion:latest','/platform:x64','/codepage:65001','/warn:4') + $refs
& dotnet $compiler @opts /target:exe /out:"$area\PortableCheck.exe" (Join-Path $project 'tests/compat/PortableCheck.cs')
if($LASTEXITCODE){throw 'build standalone tester'}
& dotnet $compiler @opts /target:exe /out:"$area\CheckSave.exe" (Join-Path $project 'tests/compat/CheckSave.cs')
if($LASTEXITCODE){throw 'build write tester'}
