# Passive checks only. This script never starts Survivalcraft.
param([string[]]$ProbeFolders = @())
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
function Assert-Check([bool]$Ok,[string]$Reason) {
    if (!$Ok) { throw $Reason }
}
foreach($v in '1.9.3.1','1.9.5.1'){
    $path=Join-Path $root "dist/SurvivalcraftAtmosphere-$v.scmod"
    $zip=[IO.Compression.ZipFile]::OpenRead($path)
    try {
        $dll='SurvivalcraftAtmosphere.dll'
        Assert-Check ($zip.Entries.Count -eq 2 -and $null -ne $zip.GetEntry($dll)) "Unexpected archive contents $v"
        $rd=[IO.StreamReader]::new($zip.GetEntry('modinfo.json').Open())
        try {$info=$rd.ReadToEnd() | ConvertFrom-Json} finally {$rd.Dispose()}
        Assert-Check ($info.Settings[0].Items.Count -eq 11 -and $info.Version -eq '0.8.1') "Missing settings or version $v"
        Assert-Check ($info.ApiVersion -eq $v -and $info.PackageName -eq 'zh667.SurvivalcraftAtmosphere' -and $info.NonPersistentMod) "Manifest failed $v"
        $stream=$zip.GetEntry($dll).Open()
        try {$digest=(Get-FileHash -InputStream $stream).Hash} finally {$stream.Dispose()}
        $file="$root/src/bin/$v/Release/net10.0/$dll"
        $stream=[IO.File]::OpenRead($file)
        $pe=[System.Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $meta=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            Assert-Check ($meta.ManifestResources.Count -eq 0) "Unexpected bundled resources $v"
            foreach($entry in $meta.MethodDefinitions) {
                $method=$meta.GetString($meta.GetMethodDefinition($entry).Name)
                Assert-Check ($method -notin 'DrawMeadow','LoadArt') "Unexpected rendering code $method"
            }
        } finally { $pe.Dispose(); $stream.Dispose() }
        $built=(Get-FileHash -LiteralPath "$root/src/bin/$v/Release/net10.0/$dll").Hash
        Assert-Check ($digest -eq $built) "Archive is stale $v"
        Write-Output "$v manifest, DLL and packaging OK"
    } finally {$zip.Dispose()}
}
foreach($folder in $ProbeFolders) {
    $lines=Get-Content -LiteralPath "$folder/probe.txt"
    $v=$lines[0].Split(' ')[0]
    Assert-Check ($v -in '1.9.3.1','1.9.5.1') 'Unexpected probe version'
    Assert-Check ($lines[-1] -eq 'PASS') "Incomplete probe $v"
    $name="SurvivalcraftAtmosphere-$v.scmod"
    Assert-Check ((Get-FileHash -LiteralPath "$root/dist/$name").Hash -eq (Get-FileHash -LiteralPath "$folder/Mods/$name").Hash) "Probe did not test this exact archive $v"
    Assert-Check ($lines -contains 'settings verified') 'Missing settings'
    Assert-Check ((Get-Item -LiteralPath "$folder/ScreenCapture/settings.png").Length -gt 1024) 'Empty settings screenshot'
    foreach($mode in 'off','full','eco'){
        Assert-Check (@($lines | Where-Object { $_.StartsWith("timing $mode ") }).Count -eq 3) "Missing timings for $mode"
    }
    $checks=@{
        economy='eco mirror native'
        clouds='clouds'
        wind='native terrain'
        windLater='native terrain'
        basin='water deep beds'
        basinLater='water deep beds'
        day='native rays water beds shore lava falls float leaves embers dust'
        rawNight='fireflies'
        night='post fireflies mist'
        underwater='submerged'
        skyOnly='water'
        shadow='shadow mirror'
        unshadowed=''
        lantern='lamps blue'
        rain='fronts weather mist'
        sunset='leaves mist'
        snow='fronts weather'
        sand='fronts weather'
        dam=''
        without=''
    }
    foreach ($key in $checks.Keys) {
        $line=$lines | Where-Object { $_.StartsWith("$key ") }
        Assert-Check ($null -ne $line) "Missing $key $v"
        foreach ($stat in $checks[$key].Split(' ')) {
            if($stat) {Assert-Check ($line -match "\b$stat=[1-9]\d*") "Missing $stat in $key $v"}
        }
        $shot=Get-Item -LiteralPath "$folder/ScreenCapture/$key.png"
        Assert-Check ($shot.Length -gt 1024) "Empty $key image"
        if($key -eq 'skyOnly'){Assert-Check ($line -match '\bmirror=0\b') 'Reflection pass did not stop'}
        if($key -eq 'unshadowed'){Assert-Check ($line -match '\bshadow=0\b') 'Shadow pass did not stop'}
        if($key -eq 'lantern'){Assert-Check ($line -match '\blamps=[3-6]\b') 'Colored light missing'}
        if($key -eq 'dam'){Assert-Check ($line -match '\bfalls=0\b') 'Waterfall persisted after dam'}
    }
    foreach($pair in 'wind,windLater','basin,basinLater','day,without','shadow,unshadowed','shadow,skyOnly','night,rawNight') {
        $names=$pair.Split(',')
        $hashes=foreach($key in $names){(Get-FileHash -LiteralPath "$folder/ScreenCapture/$key.png").Hash}
        Assert-Check ($hashes[0] -ne $hashes[1]) "Duplicate screenshots $pair"
    }
    foreach($key in @($checks.Keys)+@('settings')) {
        $header=[IO.File]::ReadAllBytes((Get-Item -LiteralPath "$folder/ScreenCapture/$key.png").FullName)
        Assert-Check ([BitConverter]::ToString($header,0,8) -eq '89-50-4E-47-0D-0A-1A-0A') "Invalid PNG $key"
        Assert-Check ([BitConverter]::ToString($header,16,8) -eq '00-00-04-80-00-00-02-88') "Unexpected image size $key"
    }
    Assert-Check (-not (Select-String -LiteralPath "$folder/Bugs/Game.log" -Pattern 'ERROR:|FATAL:|Unhandled exception' -Quiet)) 'Errors in game log'
    Write-Output "$v probe counts, screenshots and tested archive OK"
}
