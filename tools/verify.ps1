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
        Assert-Check ($info.ApiVersion -eq $v -and $info.PackageName -eq 'zh667.SurvivalcraftAtmosphere' -and $info.NonPersistentMod) "Manifest failed $v"
        $stream=$zip.GetEntry($dll).Open()
        try {$digest=(Get-FileHash -InputStream $stream).Hash} finally {$stream.Dispose()}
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
    $checks=@{
        clouds='clouds'
        wind='blades terrain'
        windLater='blades terrain'
        basin='water deep beds'
        basinLater='water deep beds'
        day='rays water beds shore lava falls float leaves embers dust'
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
    Write-Output "$v probe counts, screenshots and tested archive OK"
}
