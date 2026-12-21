#requires -Version 7.2
param([Parameter(Mandatory)][string]$Archive)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$zip = (Resolve-Path -LiteralPath $Archive).Path
if ((Get-FileHash $zip).Hash -ne ((Get-Content "$zip.sha256" -Raw) -split '\s+')[0]) { throw 'Checksum mismatch' }
$check = Join-Path $PSScriptRoot ('obj/運営 テスト-' + [guid]::NewGuid().ToString('N').Substring(0,8))
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $check)
$kit = Join-Path $check 'Mahjong-Organizer'
Push-Location (Split-Path $PSScriptRoot)
try {
    foreach ($path in 'Start.html','Config/organizer.flag','App/Mahjong.Gui.exe','Runtime/LICENSE.txt','Runtime/ThirdPartyNotices.txt') {
        if (!(Test-Path "$kit/$path")) { throw "Missing: $path" }
    }
    foreach ($dir in 'Players','Results','Replays') {
        if (Get-ChildItem "$kit/$dir" -Force) { throw "Unexpected contents: $dir" }
    }
    if ((Test-Path "$kit/Config/gui.json") -or (Get-ChildItem $kit -File -Recurse | Where-Object Name -Match '\.Tests\.|StrongAI|\.(pdb|log|jsonl|csv|pyc)$')) { throw 'Unexpected data' }
    if (Get-ChildItem $kit -Recurse -Filter *.dll) { throw 'Unbundled DLL in portable edition' }
    $alone = [IO.Directory]::CreateDirectory("$check/単体 テスト").FullName
    Copy-Item "$kit/App/Mahjong.Gui.exe" $alone
    & "$alone/Mahjong.Gui.exe" --prepare | Out-Host
    if ($LASTEXITCODE -or !(Test-Path "$alone/Config/settings.json")) { throw 'Standalone startup failed' }
    Push-Location $alone
    try {
        & .\Mahjong.Gui.exe --host Config/settings.json 100 --replay-dir Results | Select-Object -Last 1 | Out-Host
        if ($LASTEXITCODE) { throw 'Standalone game failed' }
        $log = (Get-ChildItem Results -Filter '*.jsonl').FullName
        & .\Mahjong.Gui.exe --host --replay $log --summary | Select-Object -Last 1 | Out-Host
        if ($LASTEXITCODE) { throw 'Standalone replay failed' }
    }
    finally { Pop-Location }
    dotnet publish Mahjong.Gui.Tests -c Release --no-self-contained -m:1 -p:UseSharedCompilation=false -p:DebugType=None --artifacts-path "$check/obj" -o "$check/tests" -v:q
    if ($LASTEXITCODE) { throw 'Test build failed' }
    Set-Location $kit
    $settings = Get-Content Config/settings.json -Raw | ConvertFrom-Json
    if ($settings.mode -ne 'test' -or $settings.replay_directory -ne 'Results') { throw 'Unexpected defaults' }
    foreach ($mode in 'test','match') {
        $settings.mode = $mode
        $settings | ConvertTo-Json -Depth 8 | Set-Content Config/settings.json
        $count = if ($mode -eq 'test') { 1 } else { 2 }
        & "$check/tests/Mahjong.Gui.Tests.exe" --stress $count 100 --manual
        if ($LASTEXITCODE) { throw "GUI failed: $mode" }
        $label = if ($mode -eq 'test') { 'リハーサル' } else { '本番' }
        $csvs = @(Get-ChildItem Replays -Recurse -Filter '*.csv' | Where-Object { $_.Directory.Parent.Name -eq $label } | Sort-Object Name)
        if ($csvs.Count -ne $count) { throw 'Snapshot count' }
        $points = @(0,0,0,0)
        $n = 0
        foreach ($csv in $csvs) {
            $n++
            $rows = @(Import-Csv $csv.FullName)
            if ($rows.Count -ne 4) { throw 'Row count' }
            $log = Join-Path $csv.DirectoryName $rows[0].牌譜
            & .\App\Mahjong.Host.exe --replay $log --summary | Out-Null
            if ($LASTEXITCODE) { throw 'Replay failed' }
            $end = Get-Content $log -Tail 1 | ConvertFrom-Json
            foreach ($r in $end.results) {
                $points[$r.seat] += [decimal]$r.points
                $row = $rows | Where-Object { [int]$_.席番号 -eq $r.seat + 1 }
                if ($row.区分 -ne $label -or [int]$row.半荘 -ne $n -or [decimal]$row.累計pt -ne $points[$r.seat] -or [int]$row.終了点 -ne $r.score -or [int]$row.今回順位 -ne $r.rank) { throw 'CSV mismatch' }
            }
        }
    }
    Write-Host "Organizer OK: $kit"
}
finally { Pop-Location }
