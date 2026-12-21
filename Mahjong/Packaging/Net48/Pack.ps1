# Invoked by Probe.ps1 -Package after a clean build.
param([Parameter(Mandatory)][string]$BuildRoot, [switch]$External)
$ErrorActionPreference = 'Stop'
$stage = Join-Path $BuildRoot 'payload'
$bin = "$BuildRoot/Mahjong.Gui/bin/Release/net48"
$notices = "$stage/Notices"
[void][IO.Directory]::CreateDirectory($notices)
Get-ChildItem $bin -File -Include *.exe,*.dll -Recurse | Copy-Item -Destination $stage
Copy-Item "$BuildRoot/Mahjong.StrongAI/bin/Release/net48/Mahjong.StrongAI.exe" $stage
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
$bundle = "$BuildRoot/payload.lzms"
$archive = "$BuildRoot/payload.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $archive, [IO.Compression.CompressionLevel]::NoCompression, $false)
Add-Type -Path "$PSScriptRoot/Compress.cs"
[IO.File]::WriteAllBytes($bundle, [MahjongCompressor]::Encode([IO.File]::ReadAllBytes($archive)))
dotnet build "$PSScriptRoot/SingleFile/Mahjong.csproj" -c Release -m:1 "-p:BundlePath=$bundle" "-p:BaseIntermediateOutputPath=$BuildRoot/launcher/obj/" "-p:BaseOutputPath=$BuildRoot/launcher/bin/" -p:UseSharedCompilation=false -p:NuGetAudit=true -v:q
if ($LASTEXITCODE) { throw 'Single-file build failed' }
$single = "$BuildRoot/package"
[void][IO.Directory]::CreateDirectory($single)
Copy-Item "$BuildRoot/launcher/bin/Release/net48/Mahjong.exe" $single
$version = ([xml](Get-Content "$PSScriptRoot/../../Directory.Build.props" -Raw)).Project.PropertyGroup[0].Version
if ((Get-Item "$single/Mahjong.exe").VersionInfo.ProductVersion -ne $version -or
    !(Select-String -LiteralPath "$stage/Readme.txt" -SimpleMatch -Pattern "v$version")) { throw 'Release version mismatch' }
$zip = "$BuildRoot/Mahjong-v$version-Windows11.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($single, $zip, [IO.Compression.CompressionLevel]::SmallestSize, $false)
$test = "$BuildRoot/配布 テスト"
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $test)
if ((Get-ChildItem $test -Force).Count -ne 1) { throw 'Expected a single file' }
$gui = Start-Process -FilePath "$test/Mahjong.exe" -ArgumentList '--prepare' -WorkingDirectory $BuildRoot -WindowStyle Hidden -PassThru -RedirectStandardError "$BuildRoot/setup-error.txt"
if (!$gui.WaitForExit(30000)) { $gui.Kill(); throw 'Setup timeout' }
if ($gui.ExitCode -ne 0) { throw "Setup failed: $($gui.ExitCode) $(Get-Content "$BuildRoot/setup-error.txt")" }
Push-Location $test
try {
    $settings = Get-Content Config/settings.json -Raw | ConvertFrom-Json
    if ($settings.players.Count -ne 4 -or ($settings.players | Where-Object { $_.module -ne 'Mahjong.exe' -or $_.arguments[0] -ne '--basic-ai' })) { throw 'Unexpected seats' }
    & ./Mahjong.exe --host Config/settings.json 100 --replay-dir Results | Out-Host
    if ($LASTEXITCODE) { throw 'Packaged match failed' }
    $replay = (Get-ChildItem Results -Filter '*.jsonl').FullName
    if ((Get-Content $replay -Tail 1 | ConvertFrom-Json).status -ne 'completed') { throw 'Incomplete match' }
    & ./Mahjong.exe --host --replay $replay --summary | Out-Host
    if ($LASTEXITCODE) { throw 'Replay failed' }
    & "$BuildRoot/Mahjong.Gui.Tests/bin/Release/net48/Mahjong.Gui.Tests.exe" --single-file Config/strong.json
    if ($LASTEXITCODE) { throw 'Single-file role test failed' }
    & ./Mahjong.exe --host Config/strong.json 2000 --replay-dir Strong | Out-Null
    if ($LASTEXITCODE) { throw 'Packaged StrongAI match failed' }
    $strongReplay = (Get-ChildItem Strong -Filter '*.jsonl').FullName
    if ((Get-Content $strongReplay -Tail 1 | ConvertFrom-Json).status -ne 'completed') { throw 'Incomplete StrongAI match' }
    & ./Mahjong.exe --host --replay $strongReplay --summary | Out-Null
    if ($LASTEXITCODE) { throw 'StrongAI replay failed' }
    Write-Host 'Packaged StrongAI + 3 BasicAI match and replay passed'
    if ($External) {
        $settings.players[0].module = (Resolve-Path "$PSScriptRoot/../../Mahjong.BasicAI.Python/player.py").Path
        $settings.players[1].module = (Resolve-Path "$PSScriptRoot/../../Mahjong.BasicAI.JS/player.js").Path
        foreach ($seat in 0,1) { $settings.players[$seat].arguments = @('--config','Config/basic.json') }
        $settings | ConvertTo-Json -Depth 30 | Set-Content Config/mixed.json
        & ./Mahjong.exe --host Config/mixed.json 100 --replay-dir Mixed | Out-Null
        if ($LASTEXITCODE) { throw 'Mixed match failed' }
        $expected = @(Get-Content $replay | Select-Object -Skip 1)
        $actual = @(Get-Content Mixed/*.jsonl | Select-Object -Skip 1)
        if (![Linq.Enumerable]::SequenceEqual([string[]]$expected, [string[]]$actual)) {
            throw 'Packaged mixed replay differs from BasicAI'
        }
        Write-Host "Packaged Python + JavaScript + 2 EXEs matched $($actual.Count) rows"
    }
    $files = @(Get-ChildItem -Recurse -File | Where-Object Extension -in '.exe','.dll')
    if ($files.Count -ne 1 -or $files[0].Name -ne 'Mahjong.exe') { throw 'Unexpected executable or library' }
} finally { Pop-Location }
$out = Join-Path $PSScriptRoot '../../Packages'
[void][IO.Directory]::CreateDirectory($out)
Write-Host "Mahjong.exe: $((Get-Item "$single/Mahjong.exe").Length) bytes, ZIP: $((Get-Item $zip).Length) bytes"
Copy-Item $zip $out -Force
Get-FileHash $zip | Format-List
