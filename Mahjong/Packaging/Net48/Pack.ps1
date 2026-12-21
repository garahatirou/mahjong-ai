# Invoked by Probe.ps1 -Package after a clean build.
param([Parameter(Mandatory)][string]$BuildRoot)
$ErrorActionPreference = 'Stop'
$stage = Join-Path $BuildRoot 'package'
$bin = "$BuildRoot/Mahjong.Gui/bin/Release/net48"
$notices = "$stage/Notices"
[void][IO.Directory]::CreateDirectory($notices)
Get-ChildItem $bin -File -Include *.exe,*.dll,*.exe.config -Recurse | Copy-Item -Destination $stage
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
} finally { Pop-Location }
$out = Join-Path $PSScriptRoot '../../Packages'
[void][IO.Directory]::CreateDirectory($out)
Copy-Item $zip $out -Force
Get-FileHash $zip | Format-List
