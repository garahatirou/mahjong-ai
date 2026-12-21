#requires -Version 7.2
# Build from the shared projects. Keep probe and distribution outputs isolated.
param([int[]]$Seeds = @(100, 101, 2026), [switch]$Package, [switch]$External)
$ErrorActionPreference = 'Stop'
if ($External -and !$Package) { throw 'Use -External with -Package' }
$root = Split-Path (Split-Path $PSScriptRoot)
$work = Join-Path $PSScriptRoot ('obj/run-' + [guid]::NewGuid().ToString('N').Substring(0,8))
Write-Host "Net48 probe: $work"
[void][IO.Directory]::CreateDirectory($work)
[void][IO.Directory]::CreateDirectory("$work/Config")
Copy-Item "$root/Config/basic.json" "$work/Config/basic.json"
Push-Location $work
try {
    $project = if ($Package) { 'Mahjong.Gui.Tests' } else { 'Mahjong.Gui' }
    dotnet build "$root/$project" -c Release -p:MahjongNet48=true "-p:MahjongBuildRoot=$work" "-p:MahjongBundle=$Package" "-p:FrameworkProbe=$(!$Package)" -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false -v:q *> build.log
    $rc = $LASTEXITCODE
    Get-Content build.log | Select-Object -Last 4
    if ($rc) { exit $rc }
    $bin = 'Mahjong.Gui/bin/Release/net48'
    $files = Get-ChildItem $bin -Recurse -File | Measure-Object Length -Sum
    [IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $bin).Path, "$work/size-only.zip")
    Write-Host "GUI output: $($files.Count) files, $($files.Sum) bytes; compressed: $((Get-Item size-only.zip).Length) bytes"
    if ($Package) {
        dotnet build "$root/Mahjong.StrongAI" -c Release -p:MahjongNet48=true "-p:MahjongBuildRoot=$work" -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false -v:q
        if ($LASTEXITCODE) { throw 'StrongAI build failed' }
        & "$PSScriptRoot/Pack.ps1" -BuildRoot $work -External:$External
        return
    }
    foreach ($version in 'net48','net10.0') {
        $players = foreach ($seat in 0..3) {
            $exe = "Mahjong.BasicAI/bin/{configuration}/$version/Mahjong.BasicAI.exe"
            if ($version -eq 'net10.0') { $exe = Join-Path $root $exe }
            @{seat=$seat;module=$exe;arguments=@('--config','Config/basic.json')}
        }
        $config = if ($version -eq 'net48') { 'settings' } else { 'baseline' }
        @{mode='test';response_timeout_ms=5000;players=$players} | ConvertTo-Json -Depth 5 | Set-Content "Config/$config.json"
    }
    $host48 = "$work/Mahjong.Host/bin/Release/net48/Mahjong.Host.exe"
    $host10 = "$root/Mahjong.Host/bin/Release/net10.0/Mahjong.Host.exe"
    if (!(Test-Path $host10)) { throw 'Build Mahjong.sln in Release first' }
    function Test-Match($exe, $config, $folder, $seed) {
        & $exe "Config/$config.json" $seed --replay-dir $folder | Out-Null
        if ($LASTEXITCODE) { throw "$config failed on seed $seed" }
        $log = (Get-ChildItem $folder -Filter "*-$seed.jsonl").FullName
        $rows = Get-Content $log
        if (($rows[-1] | ConvertFrom-Json).status -ne 'completed') { throw 'Incomplete match' }
        return $log
    }
    foreach ($seed in ($Seeds | Select-Object -Unique)) {
        $a = Test-Match $host10 baseline baseline $seed
        $b = Test-Match $host48 settings framework $seed
        foreach ($pair in @(@($host10,$b),@($host48,$a))) {
            & $pair[0] --replay $pair[1] --summary | Out-Null
            if ($LASTEXITCODE) { throw "Cross-version replay failed on seed $seed" }
        }
        $expected = @(Get-Content $a | Select-Object -Skip 1)
        $actual = @(Get-Content $b | Select-Object -Skip 1)
        if (![Linq.Enumerable]::SequenceEqual([string[]]$expected,[string[]]$actual)) { throw "Replay mismatch on seed $seed" }
        Write-Host "Seed $seed matched: $($actual.Count) rows after header"
    }
    & "$bin/Mahjong.Gui.exe" --probe | Out-Host
    $status = $LASTEXITCODE
    Get-Content WpfProbe.txt
    if ($status -or !(Test-Path 'table.png') -or !(Test-Path 'result.png')) { throw 'WPF probe failed' }
}
finally { Pop-Location }
