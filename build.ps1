param([switch]$Test,[switch]$Assets,[string]$BuildDir="bin")
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$compiler = (Get-ChildItem -Path "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$lib = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
if(!(Test-Path -LiteralPath "$lib\PresentationCore.dll")){ $lib="$env:windir\Microsoft.NET\Framework64\v4.0.30319" }
$refs = @("mscorlib","System","System.Core","System.Drawing","System.Xaml","System.Xml","System.Xml.Linq","System.Runtime.Serialization","System.IO.Compression","System.Windows.Forms","WindowsBase","PresentationCore","PresentationFramework","System.Web.Extensions","System.Numerics") | ForEach-Object {
  $file=Join-Path $lib ("$_.dll")
  if(!(Test-Path -LiteralPath $file)){$file=Join-Path "$lib\WPF" ("$_.dll")}
  "/r:$file"
}
if (-not $compiler) { throw "Install the .NET SDK to build." }
$opts = @('/nostdlib+','/noconfig','/nologo','/optimize+','/checked-','/deterministic+','/utf8output','/langversion:latest','/platform:x64','/codepage:65001','/warn:4') + $refs
New-Item -Path $BuildDir -ItemType Directory -Force | Out-Null
if($Assets) {
   & dotnet $compiler @opts /target:exe /out:"$BuildDir\Art.exe" "tools\Artwork.cs"
   if($LASTEXITCODE -ne 0){throw 'Artwork compilation failed'}
   & ".\$BuildDir\Art.exe"
   if($LASTEXITCODE -ne 0){throw 'Artwork failed'}
}
$resources = @(Get-ChildItem -File -Path "resources\*" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" })
$src = @((Get-ChildItem -Path "src\*.cs" -File).FullName)
if ($Test) {
   $cases=@((Get-ChildItem -Path "tests\*.cs" -File).FullName)
   & dotnet $compiler @opts /target:exe /main:Jietu.Check /out:"$BuildDir\Check.exe" /win32manifest:app.manifest @resources @src @cases
} else {
   & dotnet $compiler @opts /target:winexe /main:Jietu.Program /out:"$BuildDir\解图.exe" /win32icon:resources\jietu.ico /win32manifest:app.manifest @resources @src
}
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}

} finally { Pop-Location }
