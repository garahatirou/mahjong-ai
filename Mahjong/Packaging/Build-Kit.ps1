#requires -Version 7.2
[CmdletBinding()]
param([switch]$Organizer, [switch]$UseInstalledRuntime, [switch]$Net48)
if ($Net48 -and ($Organizer -or $UseInstalledRuntime)) { throw '-Net48 is for the Windows 11 participant kit only.' }
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$IsWindows -or [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64') {
    throw 'Build on Windows x64.'
}
$root = Split-Path $PSScriptRoot
$destination = Join-Path $root 'Distribution'
[void][IO.Directory]::CreateDirectory($destination)
$build = Join-Path $PSScriptRoot ('obj/build-' + [guid]::NewGuid().ToString('N'))
$kitName = if ($Organizer) { 'Mahjong-Organizer' } else { 'Mahjong-AI-Kit' }
$edition = if ($UseInstalledRuntime) { 'Desktop10' } else { 'Portable' }
$kit = Join-Path $build $kitName
$utf8 = [Text.UTF8Encoding]::new($false)
function Write-KitText($relative, $text) {
    $file = Join-Path $kit $relative
    [void][IO.Directory]::CreateDirectory((Split-Path $file))
    [IO.File]::WriteAllText($file, $text, $utf8)
}
function Copy-KitFile([string]$source, [string]$relative = $source) {
    $path = Join-Path $kit $relative
    [void][IO.Directory]::CreateDirectory((Split-Path $path))
    Copy-Item -LiteralPath $source -Destination $path
}
Push-Location $root
try {
    $out = Join-Path $build 'publish'
    $basic = 'App/Mahjong.Gui.exe'
    $compilerOptions = @()
    if ($Net48) {
        $release = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup[0].Version
        $version = "Framework 4.8 / Mahjong v$release"
        $basic = 'App/Lib/Mahjong.BasicAI.exe'
        $sourceZip = "$root/Packages/Mahjong-v$release-Windows11.zip"
        if ((Get-FileHash $sourceZip).Hash -ne ((Get-Content "$sourceZip.sha256" -Raw) -split '\s+')[0]) { throw 'Source ZIP checksum mismatch' }
        [IO.Compression.ZipFile]::ExtractToDirectory($sourceZip, $out)
        if ((Get-Item "$out/Mahjong.Gui.exe").VersionInfo.ProductVersion -ne $release) { throw 'Release version mismatch' }
        foreach ($file in Get-ChildItem $out -File -Recurse) {
            $relative = [IO.Path]::GetRelativePath($out, $file.FullName)
            Copy-KitFile $file.FullName "App/$relative"
        }
    } else {
        $dotnet = Split-Path (Get-Command dotnet.exe).Source
        [string[]]$runtimeArgs = if ($UseInstalledRuntime) { '-p:SelfContained=false' } else {
            @('--self-contained','-p:EnableCompressionInSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true')
        }
        dotnet publish Mahjong.Gui -c Release -r win-x64 @runtimeArgs -m:1 -v:q `
            -p:PortableKit=true -p:SatelliteResourceLanguages=ja `
            -p:DebugType=None -p:UseSharedCompilation=false --artifacts-path "$build/artifacts" -o $out
        if ($LASTEXITCODE) { throw 'Portable publish failed' }
        $deps = Get-Content "$build/artifacts/bin/Mahjong.Gui/release_win-x64/Mahjong.Gui.deps.json" -Raw | ConvertFrom-Json -AsHashtable
        $version = ($deps.libraries.Keys | Where-Object { $_ -like 'runtimepack.Microsoft.NETCore.App.Runtime.win-x64/*' }) -replace '^.*/',''
        if ($UseInstalledRuntime) { $version = '10 Desktop x64 required' }
        if (!$version) { throw 'Cannot identify bundled runtime' }
        Copy-KitFile "$out/Mahjong.Gui.exe" 'App/Mahjong.Gui.exe'
        foreach ($name in 'LICENSE.txt','ThirdPartyNotices.txt') { Copy-KitFile "$dotnet/$name" "Runtime/$name" }
    }
    $launcher = 'Mahjong.Host.exe'
    if (!$Net48) {
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /utf8output /optimize+ @compilerOptions "/out:$out\$launcher" "$pwd\Packaging\ConsoleHost.cs"
        if ($LASTEXITCODE) { throw 'Console launcher build failed' }
        Copy-KitFile "$out/$launcher" "App/$launcher"
    }
    [void][IO.Directory]::CreateDirectory("$kit/Replays")
    Write-KitText 'Config/portable.flag' 'Portable'
    $basicArgs = if ($Net48) { @('--config','Config/basic.json') } else { @('--basic-ai','--config','Config/basic.json') }
    if ($Organizer) {
        foreach ($folder in 'Players','Results') {
            [void][IO.Directory]::CreateDirectory("$kit/$folder")
        }
        Copy-KitFile 'Config/basic.json'
        Copy-KitFile 'Packaging/Organizer.html' 'Start.html'
        Copy-KitFile 'Packaging/フォルダー構成.md' 'フォルダー構成.md'
        foreach ($file in 'Rules.md','RuleOptionsDraft.md') { Copy-KitFile "Docs/$file" }
        Write-KitText 'Config/organizer.flag' 'Organizer GUI'
        $players = foreach ($i in 0..3) {
            [ordered]@{seat=$i; module=$basic; arguments=$basicArgs}
        }
        Write-KitText 'Config/settings.json' ([ordered]@{mode='test';response_timeout_ms=5000;players=$players;replay_directory='Results'} | ConvertTo-Json -Depth 6)
        Write-KitText 'VERSION.txt' "Mahjong Organizer / Windows x64 / JSON Lines v1 / riichi-options-v6 / .NET $version / $(Get-Date -Format yyyy-MM-dd)"
    }
    else {
        foreach ($name in 'Mahjong.Core','Mahjong.Protocol','Mahjong.BasicAI') {
            foreach ($src in Get-ChildItem $name -File | Where-Object Extension -In '.cs','.csproj') {
                Copy-KitFile "$name/$($src.Name)"
            }
        }
        Copy-KitFile 'Mahjong.BasicAI/Program.cs' 'MyBotCs/Program.cs'
        Copy-KitFile 'Mahjong.BasicAI/Mahjong.BasicAI.csproj' 'MyBotCs/MyBotCs.csproj'
        foreach ($ext in 'py','js') {
            $source, $target = if ($ext -eq 'py') { 'Mahjong.BasicAI.Python','MyBotPy' } else { 'Mahjong.BasicAI.JS','MyBotJS' }
            foreach ($name in 'player','strategy','mahjong') {
                Copy-KitFile "$source/$name.$ext"
                Copy-KitFile "$source/$name.$ext" "$target/$name.$ext"
            }
        }
        foreach ($f in 'Protocol.md','Rules.md','RuleOptionsDraft.md','Examples/defense.json','Examples/practice.jsonl','Examples/expected.jsonl') {
            Copy-KitFile "Docs/$f"
        }
        Copy-KitFile 'Packaging/Start.html' 'Start.html'
        Copy-KitFile 'Packaging/Participant.md' 'README.md'
        Copy-KitFile 'Config/basic.json'
        Copy-KitFile 'Config/basic.json' 'Config/my-bot.json'
        foreach ($f in 'settings','scripts') {
            $config = Get-Content "Config/$f.json" -Raw | ConvertFrom-Json
            if ($config.players.Count -ne 4) { throw 'Expected four AI seats.' }
            $players = foreach ($i in 0..3) {
                $seat = $config.players[$i]
                if ($seat.seat -ne $i -or $seat.module -notin 'Mahjong.BasicAI/bin/{configuration}/net10.0/Mahjong.BasicAI.exe','Mahjong.BasicAI.Python/player.py','Mahjong.BasicAI.JS/player.js') {
                    throw 'Restore the stock AI settings before packaging.'
                }
                $argv = @()
                if ($seat.module.EndsWith('.exe')) { $seat.module = $basic; $argv = $basicArgs }
                [ordered]@{ seat=$i; module=$seat.module; arguments=$argv }
            }
            Write-KitText "Config/$f.json" ([ordered]@{mode='test';response_timeout_ms=5000;players=$players} | ConvertTo-Json -Depth 6)
        }
        Write-KitText 'VERSION.txt' "Mahjong AI Kit / Windows x64 / JSON Lines v1 / riichi-options-v6 / .NET $version / $(Get-Date -Format yyyy-MM-dd)"
        # The developer manual also ships in the source tree. Adjust paths and setup steps for the prebuilt kit.
        foreach ($ext in 'md','html') {
            $guide = (Get-Content "Docs/AI-Guide.$ext" -Raw).Replace("`r`n","`n")
            $guide = $guide.Replace('Mahjong.BasicAI/bin/Release/net10.0/Mahjong.BasicAI.exe',$basic)
            if (!$Net48) { $guide = $guide.Replace('、2行目に ', '、3行目に ').Replace('1行目に ', '1行目に --basic-ai、2行目に ') }
            $guide = $guide.Replace('先ほどの2行の引数','引数2行（--config と Config/basic.json）')
            $guide = $guide.Replace('Mahjong.sln','Start.html').Replace('Mahjong.Gui/bin/Release/net10.0-windows/','App/')
            $guide = $guide.Replace('dotnet run --project Mahjong.Host -c Release --no-build -- ','.\App\Mahjong.Host.exe ')
            $guide = $guide -replace '(?s)対局用のEXEがない場合は、.*?dotnet build Start\.html[^\n]+\n(?:```|</code></pre>)', '対局アプリと付属AIはビルド済みです。エクスプローラーから App フォルダーの Mahjong.Gui.exe を開きます。'
            if ($ext -eq 'html') { $guide = $guide.Replace('Mahjong.Gui.exe を開きます。','Mahjong.Gui.exe を開きます。</p>') }
            $guide = $guide -replace '付属AIを比較相手として残すため、[^\n<]+', 'キットには編集用のコピーが3言語分あります。使う言語の MyBot フォルダーを選んでください。'
            $guide = $guide -replace '(?:```powershell|<pre>[^\n]*?>)\n?Copy-Item Mahjong\.BasicAI\.(Python|JS) MyBot\w+ -Recurse\n(?:```|</code></pre>)',''
            $guide = $guide -replace 'New-Item -ItemType Directory MyBotCs\nCopy-Item [^\n]+\nCopy-Item [^\n]+\n',''
            if ($guide -match 'dotnet build Start|dotnet run --project|Copy-Item Mahjong.BasicAI|New-Item -ItemType Directory') { throw "Guide adaptation failed: $ext" }
            Write-KitText "Docs/AI-Guide.$ext" $guide
        }
        $scripts = (Get-Content Docs/ScriptAI.md -Raw).Split('## 混成対局と一致テスト')[0]
        Write-KitText 'Docs/ScriptAI.md' ($scripts + (Get-Content 'Packaging/Mixed.md' -Raw))
        $replay = (Get-Content Docs/Replay.md -Raw).Replace('ビルド後、Mahjong フォルダー','Mahjong-AI-Kit フォルダー').Replace('Mahjong.Host\bin\Debug\net10.0','App')
        Write-KitText 'Docs/Replay.md' $replay
    }

    if ($Net48) {
        foreach ($file in 'Start.html','README.md','Docs/AI-Guide.md','Docs/AI-Guide.html','Docs/ScriptAI.md','Docs/Replay.md') {
            $body = (Get-Content "$kit/$file" -Raw)
            $body = $body.Replace('App\Mahjong.Host.exe','App\Lib\Mahjong.Host.exe').Replace('App/Mahjong.Host.exe','App/Lib/Mahjong.Host.exe')
            $body = $body.Replace('対局アプリと付属AIは .NET 10 を内蔵しています。','対局アプリと付属AIは Windows 11 標準の .NET Framework 4.8 以降で動作します。')
            $body = $body.Replace('初回起動時に一時フォルダーへ実行用ファイルを自動展開します。','')
            $body = $body -replace '(?m)^- \[\.NET ライセンス\].*$', '- 本体の説明書とライセンスは App/Readme.txt と App/Notices/ に収録しています。'
            $body = $body.Replace('対局アプリと付属AIは準備済みです。','四人打ち麻雀 v' + $release + ' ／ 参加者向けテストモード。')
            $body = $body.Replace('Mahjong.BasicAI.Python/','MyBotPy/').Replace('Mahjong.BasicAI.JS/','MyBotJS/').Replace('Mahjong.BasicAI/Program.cs','MyBotCs/Program.cs')
            Write-KitText $file $body
        }
    }
    if ($UseInstalledRuntime) {
        $note = 'この軽量版は .NET 10 Desktop Runtime（Windows x64）導入済みのPC用です。未導入のPCでは通常版を使用してください。'
        foreach ($file in 'Start.html','README.md') {
            if (!(Test-Path "$kit/$file")) { continue }
            $body = Get-Content "$kit/$file" -Raw
            $body = $body -replace '対局アプリと付属AIは \.NET (10 )?を内蔵しています。',''
            $body = $body -replace '初回起動時に一時フォルダーへ実行用ファイルを自動展開します。',''
            if ($file -eq 'Start.html') { $body = $body.Replace('</header>', "<p>$note</p></header>") }
            else { $body = "$note`n`n$body" }
            Write-KitText $file $body
        }
    }
    Push-Location $kit
    try {
        $expected = Get-Content "$root/Docs/Examples/expected.jsonl" | ConvertFrom-Json
        $actual = Get-Content "$root/Docs/Examples/practice.jsonl" | & ".\$basic" @basicArgs | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or $actual.Count -ne 8) { throw 'Bundled AI did not answer all requests.' }
        for ($i=0; $i -lt 8; $i++) {
            if ($actual[$i].type -ne 'action_response' -or $actual[$i].request_id -ne $expected[$i].request_id -or $actual[$i].action_id -ne $expected[$i].action_id) {
                throw "Unexpected response $i"
            }
        }
    }
    finally { Pop-Location }
    $prefix = if ($UseInstalledRuntime) { "$kitName-$edition" } else { $kitName }
    $filename = "$prefix-win-x64-$(Get-Date -Format yyyyMMdd-HHmmss).zip"
    if ($Net48) {
        $filename = "$kitName-v$release-Windows11.zip"
        $destination = $build
    }
    $zip = Join-Path $destination $filename
    [IO.Compression.ZipFile]::CreateFromDirectory($kit, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    [IO.File]::WriteAllText("$zip.sha256", "$hash  $filename`n", $utf8)
    if ($Net48) {
        Copy-Item $zip,"$zip.sha256" "$root/Packages" -Force
        $zip = Join-Path "$root/Packages" $filename
    }
    Write-Host "$zip ($([math]::Round((Get-Item $zip).Length/1MB,1)) MiB)"
    Write-Host "SHA256 $hash"
}
finally { Pop-Location }
