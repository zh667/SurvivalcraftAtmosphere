param(
    [string]$InstallRoot = 'D:\下载',
    [ValidateSet('1.9.3.1','1.9.5.1')][string[]]$Versions = @('1.9.3.1','1.9.5.1'),
    [switch]$Probe
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Write-ModArchive([string]$Path,[string]$Dll,$Info) {
    $stream=[IO.File]::Create($Path)
    try {
        $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
        try {
            $bytes=[Text.Encoding]::UTF8.GetBytes(($Info | ConvertTo-Json -Depth 6))
            $entry=$zip.CreateEntry('modinfo.json').Open()
            try {$entry.Write($bytes,0,$bytes.Length)} finally {$entry.Dispose()}
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$Dll,[IO.Path]::GetFileName($Dll)) | Out-Null
        } finally {$zip.Dispose()}
    } finally {$stream.Dispose()}
    Get-Item -LiteralPath $Path | Select-Object Name,Length
}
[IO.Directory]::CreateDirectory("$root/dist") | Out-Null
foreach ($version in $Versions) {
    $game=Join-Path $InstallRoot "[Windows]SurvivalcraftAPI_$version"
    if (!(Test-Path -LiteralPath "$game/Survivalcraft.dll")) {throw "Missing game in $game"}
    $proj=if ($Probe) {'tests/SceneProbe.csproj'} else {'src/Visuals.csproj'}
    dotnet build "$root/$proj" -c Release "-p:ApiVersion=$version" "-p:GameDir=$game" --nologo
    if ($LASTEXITCODE) {throw "Build failed for $version"}
    $info=Get-Content -LiteralPath "$root/src/modinfo.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $info.ApiVersion=$version
    $base="bin/$version/Release/net10.0"
    Write-ModArchive "$root/dist/SurvivalcraftAtmosphere-$version.scmod" "$root/src/$base/SurvivalcraftAtmosphere.dll" $info
    if ($Probe) {
        $info.Settings=@()
        $info.Name='SceneProbe'
        $info.PackageName='local.AtmosphereSceneProbe'
        $info.Description='Only for disposable test worlds'
        $info.LoadOrder=1100
        $info.Dependencies=@{'zh667.SurvivalcraftAtmosphere'=$info.Version}
        [IO.Directory]::CreateDirectory("$root/.local/test-packages") | Out-Null
        Write-ModArchive "$root/.local/test-packages/SceneProbe-$version.scmod" "$root/tests/$base/SceneProbe.dll" $info
    }
}
