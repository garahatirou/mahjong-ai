# Invoked by Probe.ps1 -Package after a clean build.
param([Parameter(Mandatory)][string]$BuildRoot, [switch]$External)
$ErrorActionPreference = 'Stop'
$stage = Join-Path $BuildRoot 'payload'
$bin = "$BuildRoot/Mahjong.Gui/bin/Release/net48"
$notices = "$stage/Notices"
[void][IO.Directory]::CreateDirectory($notices)
Get-ChildItem $bin -File | Where-Object { $_.Extension -in '.exe','.dll','.config' } | Copy-Item -Destination $stage
# Copy separate app configuration files with their corresponding executables.
foreach ($project in 'Mahjong.BasicAI','Mahjong.Host','Mahjong.StrongAI') {
    $folder = "$BuildRoot/$project/bin/Release/net48"
    Get-ChildItem $folder -File | Where-Object { $_.Name -in "$project.exe", "$project.exe.config" } | Copy-Item -Destination $stage -Force
}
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
# Produce a transparent multi-file distribution; do not invoke the historical bundle loader.
$version = ([xml](Get-Content "$PSScriptRoot/../../Directory.Build.props" -Raw)).Project.PropertyGroup[0].Version
foreach ($name in 'Mahjong.Gui','Mahjong.BasicAI','Mahjong.Host','Mahjong.StrongAI') {
    $exe = "$stage/$name.exe"
    if (!(Test-Path $exe) -or (Get-Item $exe).VersionInfo.ProductVersion -ne $version) { throw "Version mismatch: $name" }
}
# Keep the GUI and its own configuration at the root. All other managed
# assemblies and executable modules retain their names under Lib.
$libName = 'Lib'
$libDir = Join-Path $stage $libName
[void][IO.Directory]::CreateDirectory($libDir)
Get-ChildItem $stage -File | Where-Object {
    $_.Extension -in '.dll','.exe','.config' -and $_.Name -notin 'Mahjong.Gui.exe','Mahjong.Gui.exe.config'
} | Move-Item -Destination $libDir
# Preserve generated binding redirects/startup settings and add standard CLR probing.
$configPath = Join-Path $stage 'Mahjong.Gui.exe.config'
$config = [xml](Get-Content -LiteralPath $configPath -Raw)
$runtime = $config.SelectSingleNode('/configuration/runtime')
if (!$runtime) { $runtime = $config.CreateElement('runtime'); [void]$config.DocumentElement.AppendChild($runtime) }
$ns = 'urn:schemas-microsoft-com:asm.v1'
$manager = [Xml.XmlNamespaceManager]::new($config.NameTable)
$manager.AddNamespace('asm', $ns)
$binding = $runtime.SelectSingleNode('asm:assemblyBinding', $manager)
if (!$binding) { $binding = $config.CreateElement('assemblyBinding', $ns); [void]$runtime.AppendChild($binding) }
$probing = $binding.SelectSingleNode('asm:probing', $manager)
if (!$probing) { $probing = $config.CreateElement('probing', $ns); [void]$binding.AppendChild($probing) }
$existing = @($probing.GetAttribute('privatePath').Split(';') | Where-Object { $_ })
$probing.SetAttribute('privatePath', ((@($existing) + $libName | Select-Object -Unique) -join ';'))
$config.Save($configPath)
if ((Get-ChildItem $stage -File -Filter '*.dll') -or
    (Get-ChildItem $stage -File -Filter '*.exe' | Where-Object Name -ne 'Mahjong.Gui.exe')) { throw 'Unexpected root assemblies' }
foreach ($name in 'Mahjong.BasicAI','Mahjong.Host','Mahjong.StrongAI') {
    if (!(Test-Path "$libDir/$name.exe") -or !(Test-Path "$libDir/$name.exe.config")) { throw "Missing module: $name" }
}
$zip = "$BuildRoot/Mahjong-v$version-Windows11.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
$test = "$BuildRoot/配布 テスト"
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $test)
$gui = Start-Process -FilePath "$test/Mahjong.Gui.exe" -ArgumentList '--prepare' -WorkingDirectory $test -PassThru -RedirectStandardError "$BuildRoot/setup-error.txt"
if (!$gui.WaitForExit(30000)) { $gui.Kill(); throw 'Setup timeout' }
if ($gui.ExitCode -ne 0) { throw "Setup failed: $($gui.ExitCode)" }
Push-Location $test
try {
    $settings = Get-Content Config/settings.json -Raw | ConvertFrom-Json
    if ($settings.players.Count -ne 4 -or ($settings.players | Where-Object { $_.module -ne 'Lib/Mahjong.BasicAI.exe' -or $_.arguments[0] -ne '--config' })) { throw 'Unexpected seats' }
    function Test-Game($file, $seed, $folder) {
        & ./Lib/Mahjong.Host.exe $file $seed --replay-dir $folder | Out-Host
        if ($LASTEXITCODE) { throw "Match failed: $file" }
        $replay = (Get-ChildItem $folder -Filter '*.jsonl').FullName
        if ((Get-Content $replay -Tail 1 | ConvertFrom-Json).status -ne 'completed') { throw 'Incomplete match' }
        & ./Lib/Mahjong.Host.exe --replay $replay --summary | Out-Host
        if ($LASTEXITCODE) { throw 'Replay failed' }
        return $replay
    }
    $baseline = Test-Game Config/settings.json 100 Results
    $settings.players[0].module = 'Lib/Mahjong.StrongAI.exe'
    $settings.players[0].arguments = @()
    $settings | ConvertTo-Json -Depth 10 | Set-Content Config/strong.json -Encoding utf8NoBOM
    $null = Test-Game Config/strong.json 2000 Strong
    if ($External) {
        $settings.players[0].module = (Resolve-Path "$PSScriptRoot/../../Mahjong.BasicAI.Python/player.py").Path
        $settings.players[1].module = (Resolve-Path "$PSScriptRoot/../../Mahjong.BasicAI.JS/player.js").Path
        foreach ($i in 0,1) { $settings.players[$i].arguments = @('--config','Config/basic.json') }
        $settings | ConvertTo-Json -Depth 10 | Set-Content Config/mixed.json -Encoding utf8NoBOM
        $mixed = Test-Game Config/mixed.json 100 Mixed
        if (![Linq.Enumerable]::SequenceEqual([string[]]@(Get-Content $baseline | Select-Object -Skip 1),[string[]]@(Get-Content $mixed | Select-Object -Skip 1))) { throw 'Mixed replay differs' }
    }
} finally { Pop-Location }
$out = Join-Path $PSScriptRoot '../../Packages'
[void][IO.Directory]::CreateDirectory($out)
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
[IO.File]::WriteAllText("$zip.sha256", "$hash  $([IO.Path]::GetFileName($zip))`n", [Text.UTF8Encoding]::new($false))
Copy-Item $zip,"$zip.sha256" $out -Force
Write-Host "Built $zip SHA256 $hash"
