#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [string]$Python,
    [string]$Node
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$zip = (Resolve-Path -LiteralPath $Archive).Path
if ((Get-FileHash $zip).Hash -ne ((Get-Content "$zip.sha256" -Raw) -split '\s+')[0]) { throw 'Checksum mismatch' }
$check = Join-Path $PSScriptRoot ('obj/展開 テスト-' + [guid]::NewGuid().ToString('N').Substring(0,8))
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $check)
Write-Host "Extracted: $check"
Push-Location (Join-Path $check 'Mahjong-AI-Kit')
try {
    if ((Get-ChildItem Replays -Force) -or (Test-Path Config/gui.json)) { throw 'Unexpected user data' }
    $files = @(Get-ChildItem -File -Recurse -Force)
    if ($files | Where-Object { $_.Extension -in '.pdb','.pyc','.log' -or $_.Name -match 'StrongAI|\.Tests\.' }) { throw 'Unexpected files' }
    foreach ($doc in $files | Where-Object Extension -In '.md','.html') {
        $body = Get-Content -LiteralPath $doc.FullName -Raw
        foreach ($match in [regex]::Matches($body,'(?:href="|\]\()([^")#]+)')) {
            $target = $match.Groups[1].Value
            if ($target -notmatch '^https?://' -and !(Test-Path -LiteralPath (Join-Path $doc.DirectoryName $target))) {
                throw "Broken link in $($doc.Name): $target"
            }
        }
    }
    Write-Host "$($files.Count) files. Checksum, contents and links passed."
    $expected = Get-Content Docs/Examples/expected.jsonl | ConvertFrom-Json
    function Test-Responses([string]$exe,[string[]]$parameters) {
        $answers = Get-Content Docs/Examples/practice.jsonl | & $exe @parameters | ConvertFrom-Json
        if ($LASTEXITCODE -or $answers.Count -ne 8) { throw "Invalid output: $exe" }
        for ($i=0; $i -lt 8; $i++) {
            if ($answers[$i].type -ne 'action_response' -or $answers[$i].request_id -ne $expected[$i].request_id -or $answers[$i].action_id -ne $expected[$i].action_id) {
                throw "Unexpected response $i from $exe"
            }
        }
        Write-Host "8 decisions matched: $exe"
    }
    $app = if (Test-Path App/Mahjong.exe) { '.\App\Mahjong.exe' } else { '.\App\Mahjong.Gui.exe' }
    if ($app -eq '.\App\Mahjong.exe') {
        $gui = Start-Process -FilePath (Resolve-Path $app).Path -ArgumentList '--prepare' -WindowStyle Hidden -PassThru -RedirectStandardError "$check/gui-error.txt"
        if (!$gui.WaitForExit(30000)) { $gui.Kill(); throw 'GUI setup timeout' }
        if ($gui.ExitCode -ne 0 -or (Test-Path App/Config) -or (Test-Path Config/organizer.flag)) {
            throw "Participant GUI setup failed ($($gui.ExitCode)). See $check/gui-error.txt"
        }
        Write-Host 'Participant GUI setup passed.'
    }
    Test-Responses $app @('--basic-ai','--config','Config/basic.json')
    $hostExe = if (Test-Path App/Mahjong.Cli.exe) { '.\App\Mahjong.Cli.exe' } else { '.\App\Mahjong.Host.exe' }
    function Test-Game($config, $seed) {
        & $hostExe $config $seed | Select-Object -Last 1 | Out-Host
        if ($LASTEXITCODE) { throw "Match failed: $config" }
        $log = (Get-ChildItem "Replays/*-$seed.jsonl").FullName
        & $hostExe --replay $log --summary | Select-Object -Last 1 | Out-Host
        if ($LASTEXITCODE -or (Get-Content $log -Tail 1 | ConvertFrom-Json).status -ne 'completed') { throw "Replay failed: $config" }
        return $log
    }
    $baseline = Test-Game Config/settings.json 100
    if ($Python -and $Node) {
        Test-Responses $Python @('-u','MyBotPy/player.py')
        Test-Responses $Node @('MyBotJS/player.js')
        dotnet build MyBotCs/MyBotCs.csproj -c Release -m:1 -p:UseSharedCompilation=false -v:q
        if ($LASTEXITCODE) { throw 'C# build failed' }
        $exe = 'MyBotCs/bin/Release/net10.0/MyBotCs.exe'
        Test-Responses ".\$exe" @('--config','Config/my-bot.json')
        $config = Get-Content Config/scripts.json -Raw | ConvertFrom-Json -AsHashtable
        $config.players[0].module = 'MyBotPy/player.py'
        $config.players[0].runtime = $Python
        $config.players[1].module = 'MyBotJS/player.js'
        $config.players[1].runtime = $Node
        $config.players[2].module = $exe
        $config.players[2].arguments = @('--config','Config/basic.json')
        $config | ConvertTo-Json -Depth 8 | Set-Content Config/test-mixed.json -Encoding utf8NoBOM
        [void][IO.Directory]::CreateDirectory("$check/mixed")
        & $hostExe Config/test-mixed.json 100 --replay-dir "$check/mixed" | Select-Object -Last 1 | Out-Host
        if ($LASTEXITCODE) { throw 'Mixed match failed' }
        $other = (Get-ChildItem "$check/mixed/*-100.jsonl").FullName
        $a = (Get-Content $baseline | Select-Object -Skip 1) -join [Environment]::NewLine
        $b = (Get-Content $other | Select-Object -Skip 1) -join [Environment]::NewLine
        if ($a -cne $b) { throw 'Mixed match differed' }
        Write-Host 'Mixed replay matched after header.'
    }
}
finally { Pop-Location }
