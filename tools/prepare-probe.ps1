param([string]$InstallRoot='D:\下载',
      [ValidateSet('1.9.3.1','1.9.5.1')][string]$Version='1.9.3.1',
      [switch]$NoBuild)
$ErrorActionPreference='Stop'
$project=Split-Path -Parent $PSScriptRoot
if (!$NoBuild) { & "$PSScriptRoot/build.ps1" -InstallRoot $InstallRoot -Versions $Version -Probe }
$source=Join-Path $InstallRoot "[Windows]SurvivalcraftAPI_$Version"
$run=Join-Path $project ('.local/probe-'+$Version+'-'+[guid]::NewGuid().ToString('N').Substring(0,8))
[IO.Directory]::CreateDirectory("$run/Mods") | Out-Null
Get-ChildItem -LiteralPath $source -File | Where-Object {
    $_.Extension -eq '.dll' -or $_.Name -in @('Survivalcraft.exe','Survivalcraft.deps.json','Survivalcraft.runtimeconfig.json','Content.zip','init.js')
} | Copy-Item -Destination $run
Copy-Item -LiteralPath "$project/dist/SurvivalcraftAtmosphere-$Version.scmod" -Destination "$run/Mods"
Copy-Item -LiteralPath "$project/.local/test-packages/SceneProbe-$Version.scmod" -Destination "$run/Mods"
New-Item -ItemType File -Path "$run/isolated-probe.flag" | Out-Null
Write-Output $run
