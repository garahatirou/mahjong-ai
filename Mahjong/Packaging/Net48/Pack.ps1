# Invoked by Probe.ps1 -Package after a clean build.
param([Parameter(Mandatory)][string]$BuildRoot, [switch]$External)
$ErrorActionPreference = 'Stop'
$stage = Join-Path $BuildRoot 'package'
$bin = "$BuildRoot/Mahjong.Gui/bin/Release/net48"
$notices = "$stage/Notices"
[void][IO.Directory]::CreateDirectory($notices)
Get-ChildItem $bin -File -Include *.exe,*.dll,*.exe.config -Recurse | Copy-Item -Destination $stage
Copy-Item "$BuildRoot/Mahjong.StrongAI/bin/Release/net48/Mahjong.StrongAI.exe*" $stage
Copy-Item "$PSScriptRoot/Readme.txt" $stage
Copy-Item "$PSScriptRoot/MIT.txt" $notices
$assets = Get-Content "$BuildRoot/Mahjong.Gui/obj/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
foreach ($key in $assets.libraries.Keys) {
    $lib = $assets.libraries[$key]
    $id = $key.Split('/')[0]
    if ($lib.type -ne 'package' -or !(Test-Path "$stage/$id.dll")) { continue }
    $dir = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ $lib.path } | Where-Object { Test-Path $_ } | Select-Object -First 1
    $nuspec = [xml](Get-Content "$dir/$id.nuspec" -Raw)
    if ($nuspec.package.metadata.license.InnerText -ne 'MIT') { throw "Check license for $id" }
    Add-Content "$notices/Packages.txt" "$key (MIT)"
    foreach ($file in Get-ChildItem $dir -Filter '*NOTICES*.txt') {
        $hash = (Get-FileHash $file.FullName).Hash
        $dest = "$notices/ThirdParty-$($hash.Substring(0,12)).txt"
        if (!(Test-Path $dest)) { Copy-Item $file.FullName $dest }
    }
}
$zip = "$BuildRoot/Mahjong-Net48-Preview.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
$test = "$BuildRoot/配布 テスト"
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $test)
$gui = Start-Process -FilePath "$test/Mahjong.Gui.exe" -ArgumentList '--prepare' -WorkingDirectory $BuildRoot -WindowStyle Hidden -PassThru
if (!$gui.WaitForExit(30000)) { $gui.Kill(); throw 'Setup timeout' }
if ($gui.ExitCode -ne 0) { throw "Setup failed: $($gui.ExitCode)" }
Push-Location $test
try {
    $settings = Get-Content Config/settings.json -Raw | ConvertFrom-Json
    if ($settings.players.Count -ne 4 -or ($settings.players | Where-Object { $_.module -ne 'Mahjong.BasicAI.exe' })) { throw 'Unexpected seats' }
    & ./Mahjong.Host.exe Config/settings.json 100 --replay-dir Results
    if ($LASTEXITCODE) { throw 'Packaged match failed' }
    $replay = (Get-ChildItem Results -Filter '*.jsonl').FullName
    if ((Get-Content $replay -Tail 1 | ConvertFrom-Json).status -ne 'completed') { throw 'Incomplete match' }
    & ./Mahjong.Host.exe --replay $replay --summary
    if ($LASTEXITCODE) { throw 'Replay failed' }
    $strong = Get-Content Config/settings.json -Raw | ConvertFrom-Json
    $strong.players[0].module = 'Mahjong.StrongAI.exe'
    $strong.players[0].arguments = @()
    $strong | ConvertTo-Json -Depth 30 | Set-Content Config/strong.json
    & ./Mahjong.Host.exe Config/strong.json 2000 --replay-dir Strong | Out-Null
    if ($LASTEXITCODE) { throw 'Packaged StrongAI match failed' }
    $strongReplay = (Get-ChildItem Strong -Filter '*.jsonl').FullName
    if ((Get-Content $strongReplay -Tail 1 | ConvertFrom-Json).status -ne 'completed') { throw 'Incomplete StrongAI match' }
    & ./Mahjong.Host.exe --replay $strongReplay --summary | Out-Null
    if ($LASTEXITCODE) { throw 'StrongAI replay failed' }
    Write-Host 'Packaged StrongAI + 3 BasicAI match and replay passed'
    if ($External) {
        $settings.players[0].module = (Resolve-Path "$PSScriptRoot/../../Mahjong.BasicAI.Python/player.py").Path
        $settings.players[1].module = (Resolve-Path "$PSScriptRoot/../../Mahjong.BasicAI.JS/player.js").Path
        $settings | ConvertTo-Json -Depth 30 | Set-Content Config/mixed.json
        & ./Mahjong.Host.exe Config/mixed.json 100 --replay-dir Mixed | Out-Null
        if ($LASTEXITCODE) { throw 'Mixed match failed' }
        $expected = @(Get-Content $replay | Select-Object -Skip 1)
        $actual = @(Get-Content Mixed/*.jsonl | Select-Object -Skip 1)
        if (![Linq.Enumerable]::SequenceEqual([string[]]$expected, [string[]]$actual)) {
            throw 'Packaged mixed replay differs from BasicAI'
        }
        Write-Host "Packaged Python + JavaScript + 2 EXEs matched $($actual.Count) rows"
    }
} finally { Pop-Location }
$out = Join-Path $PSScriptRoot '../../Packages'
[void][IO.Directory]::CreateDirectory($out)
Copy-Item $zip $out -Force
Get-FileHash $zip | Format-List
