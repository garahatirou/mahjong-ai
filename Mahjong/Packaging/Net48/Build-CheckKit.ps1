#requires -Version 7.2
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$packages = Join-Path $PSScriptRoot '../../Packages'
$work = Join-Path $PSScriptRoot ('obj/kit-' + [guid]::NewGuid().ToString('N').Substring(0,8))
$stage = "$work/check"
Write-Host "Check kit: $work"
$version = ([xml](Get-Content "$PSScriptRoot/../../Directory.Build.props" -Raw)).Project.PropertyGroup[0].Version
[IO.Compression.ZipFile]::ExtractToDirectory("$packages/Mahjong-v$version-Windows11.zip", $stage)
if (@(Get-ChildItem $stage -Force).Count -ne 1) { throw 'Expected single-file ZIP' }
(Get-FileHash "$stage/Mahjong.exe").Hash | Set-Content "$work/expected.txt" -Encoding ascii
dotnet build "$PSScriptRoot/Windows11Check/Windows11Check.csproj" -c Release -m:1 "-p:ExpectedHash=$work/expected.txt" -p:UseSharedCompilation=false -p:NuGetAudit=true -v:q
if ($LASTEXITCODE) { throw 'Check kit build failed' }
Copy-Item "$PSScriptRoot/Windows11Check/bin/Release/net48/Windows11Check.exe" $stage
Copy-Item "$PSScriptRoot/Windows11Check/Readme.txt" $stage
foreach ($exe in 'Mahjong.exe','Windows11Check.exe') {
    if ((Get-Item "$stage/$exe").VersionInfo.ProductVersion -ne $version) { throw "Version mismatch in $exe" }
}
$zip = "$work/Mahjong-v$version-Windows11-Check.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
if ($Test) {
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, "$work/起動 テスト")
    & "$work/起動 テスト/Windows11Check.exe" --auto
    if ($LASTEXITCODE) { throw 'Check kit test failed' }
}
# Keep the diagnostic ZIP in the ignored work directory, outside release assets.
Write-Host "Local check kit: $zip"
Get-FileHash $zip | Format-List
