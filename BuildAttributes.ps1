param([string]$Game = "$env:APPDATA\Vintagestory")
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot attributes
$info = Get-Content -LiteralPath "$source\modinfo.json" -Raw | ConvertFrom-Json
$version = (Get-Item -LiteralPath "$Game\VintagestoryLib.dll").VersionInfo.ProductVersion
Write-Host "Building $($info.name) against Vintage Story $version"
$dist = Join-Path $PSScriptRoot dist
$work = Join-Path $PSScriptRoot .work
[void][IO.Directory]::CreateDirectory($dist)
[void][IO.Directory]::CreateDirectory($work)
$dll = Join-Path $work GaAttributes.dll
& "$PSScriptRoot\Compile.ps1" $Game "$source\src" $dll @('Mods\VSEssentials.dll','Mods\VSSurvivalMod.dll','Lib\0Harmony.dll')
$zip = Join-Path $dist "$($info.modid)-$($info.version).zip"
Compress-Archive -LiteralPath $dll,"$source\modinfo.json","$source\assets" -DestinationPath $zip -Force
Write-Host $zip
