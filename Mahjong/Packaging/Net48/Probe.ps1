#requires -Version 7.2
# Feasibility only. Use the bundled four players, never participant submissions.
param([int[]]$Seeds = @(100, 101, 2026), [switch]$Package)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$work = Join-Path $PSScriptRoot ('obj/run-' + [guid]::NewGuid().ToString('N').Substring(0,8))
Write-Host "Net48 probe: $work"
[void][IO.Directory]::CreateDirectory($work)
foreach ($name in 'Mahjong.Core','Mahjong.Protocol','Mahjong.BasicAI','Mahjong.Host','Mahjong.Gui') {
    $dir = Join-Path $work $name
    [void][IO.Directory]::CreateDirectory($dir)
    foreach ($f in Get-ChildItem "$root/$name" -File | Where-Object Extension -In '.cs','.csproj','.xaml','.ico','.wav') {
        $path = Join-Path $dir $f.Name
        if ($f.Extension -eq '.csproj') {
            $text = (Get-Content $f.FullName -Raw) -replace 'net10.0(-windows)?','net48'
            if ($Package -and $name -eq 'Mahjong.Gui') {
                $text = $text.Replace('</Project>', '<ItemGroup><EmbeddedResource Include="../Config/basic.json" LogicalName="Mahjong.Basic.json" /></ItemGroup></Project>')
            }
            $text = $text.Replace('</Project>', @'
  <PropertyGroup>
    <LangVersion>14</LangVersion>
    <AutoGenerateBindingRedirects>true</AutoGenerateBindingRedirects>
    <DebugType>none</DebugType>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net48" Version="1.0.3" PrivateAssets="all" />
    <PackageReference Include="System.Text.Json" Version="10.0.0" />
    <Reference Include="Microsoft.CSharp" />
    <Reference Include="System.Windows.Forms" />
    <Compile Include="../../../Compat.cs" Link="Compat.cs" />
  </ItemGroup>
</Project>
'@)
            Set-Content $path $text
        } elseif ($f.Extension -eq '.cs') {
            $text = Get-Content $f.FullName -Raw
            if ($Package -and $name -eq 'Mahjong.Gui' -and $f.Name -eq 'PortableSetup.cs') {
                # The Framework WinExe cannot reliably provide console streams to the AI.
                $text = $text.Replace('"--basic-ai", ', '').Replace('Path.GetFileName(Environment.ProcessPath!)', '"Mahjong.BasicAI.exe"')
            }
            if ($name -eq 'Mahjong.Gui' -and $f.Name -eq 'Program.cs') {
                if ($Package) {
                    $text = $text.Replace('AppContext.TryGetSwitch("Mahjong.Portable", out bool value) && value', 'true')
                } else {
                    $text = $text.Replace('if (args is ["--basic-ai"', 'if (args is ["--probe"]) return WpfProbe.Run(); if (args is ["--basic-ai"')
                }
            }
            $text = $text.Replace('bin/{configuration}/net10.0/', 'bin/{configuration}/net48/')
            $text = $text.Replace('Enum.IsDefined(', 'FrameworkProbe.Defined(').Replace('.Order()', '.OrderBy(x => x)')
            $text = $text -creplace '(tiles|melds|types)\[\^1\]', '$1[$1.Length - 1]'
            $text = $text -creplace '(indicators|river|rivers\[turn\])\[\^1\]', '$1[$1.Count - 1]'
            $text = $text.Replace('args[1..]', 'args.Skip(1).ToArray()').Replace('code[..1]', 'code.Substring(0, 1)')
            $text = $text.Replace('tail[^500..]', 'tail.Substring(tail.Length - 500)').Replace('[..24]', '.Substring(0, 24)')
            $text = $text.Replace('Random.Shared.Next()', 'new Random().Next()')
            $text = $text -replace 'Array.Clear\((\w+)\);','Array.Clear($1, 0, $1.Length);'
            $text = $text.Replace('info.ArgumentList.Add(', 'info.AddArgument(')
            $text = $text.Replace('Path.IsPathFullyQualified(dir)','Path.IsPathRooted(dir)').Replace('Path.TrimEndingDirectorySeparator(dir)','dir.TrimEnd(Path.DirectorySeparatorChar)')
            $text = $text.Replace('StandardInputEncoding = new UTF8Encoding(false),','')
            $text = $text.Replace('ReadAsync(buffer)', 'ReadAsync(buffer, 0, buffer.Length)')
            $text = $text.Replace('JsonSerializer.Serialize(message).AsMemory(), deadline.Token','JsonSerializer.Serialize(message)')
            $text = $text.Replace('ReadLineAsync(deadline.Token).AsTask()', 'ReadLineAsync()')
            $text = $text.Replace('process.Kill(true)', 'process.Kill()').Replace('IsCompletedSuccessfully: true','Status: TaskStatus.RanToCompletion')
            $text = $text.Replace('Environment.ProcessPath!', 'System.Reflection.Assembly.GetEntryAssembly()!.Location')
            $text = $text.Replace('Enum.Parse<PlaySpeed>(', '(PlaySpeed)Enum.Parse(typeof(PlaySpeed), ')
            $text = $text.Replace('Enum.GetValues<SoundEffect>()', '(SoundEffect[])Enum.GetValues(typeof(SoundEffect))')
            $text = $text.Replace('samples[Math.Max(0, start - 441)..Math.Min(samples.Length, end + 882)]', 'samples.Slice(0, Math.Min(samples.Length, end + 882)).Slice(Math.Max(0, start - 441))')
            $text = $text.Replace('u8);','u8.ToArray());').Replace('melds.Reverse()', 'Enumerable.Reverse(melds)')
            $text = $text.Replace('new TaskCompletionSource(', 'new TaskCompletionSource<bool>(').Replace('next.TrySetResult()', 'next.TrySetResult(true)')
            $text = $text.Replace('line.Chunk(', 'line.ToList().Chunk(').Replace('.ReplaceLineEndings("\n")','.Replace("\r\n","\n").Replace("\r","\n")')
            $text = $text -replace 'File.Move\(temp, (\w+), true\);','if (File.Exists($1)) File.Replace(temp, $1, null); else File.Move(temp, $1);'
            $text = $text.Replace('var picker = new OpenFolderDialog { Title', 'using var picker = new System.Windows.Forms.FolderBrowserDialog { Description')
            $text = $text.Replace('picker.ShowDialog(this) == true) replayDirectory.Text = picker.FolderName;', 'picker.ShowDialog() == System.Windows.Forms.DialogResult.OK) replayDirectory.Text = picker.SelectedPath;')
            Set-Content $path $text
        } else { Copy-Item $f.FullName $path }
    }
}
Copy-Item "$root/Mahjong.Gui/Effects" "$work/Mahjong.Gui" -Recurse -Force
if (!$Package) { Copy-Item "$PSScriptRoot/WpfProbe.cs" "$work/Mahjong.Gui" }
[void][IO.Directory]::CreateDirectory("$work/Config")
Copy-Item "$root/Config/basic.json" "$work/Config/basic.json"
[void][IO.Directory]::CreateDirectory("$work/mahjong-tiles/tiles")
Copy-Item "$root/mahjong-tiles/tiles/*.png" "$work/mahjong-tiles/tiles"
Push-Location $work
try {
    dotnet build Mahjong.Gui -c Release -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false -v:q *> build.log
    $rc = $LASTEXITCODE
    Get-Content build.log | Select-Object -Last 4
    if ($rc) { exit $rc }
    $bin = 'Mahjong.Gui/bin/Release/net48'
    $files = Get-ChildItem $bin -Recurse -File | Measure-Object Length -Sum
    [IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $bin).Path, "$work/size-only.zip")
    Write-Host "GUI output: $($files.Count) files, $($files.Sum) bytes; compressed: $((Get-Item size-only.zip).Length) bytes"
    if ($Package) {
        & "$PSScriptRoot/Pack.ps1" -BuildRoot $work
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
