#requires -Version 7.2
# Run the shipped WinExe as both the host and all four seats, outside its build tree.
param(
    [ValidateRange(95,100000)][int]$Count = 500,
    [ValidateRange(0,2147483647)][int]$FirstSeed = 5000,
    [ValidateRange(1,16)][int]$Workers = 6
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$work = Join-Path $PSScriptRoot ('obj/cli-' + [guid]::NewGuid().ToString('N').Substring(0,8))
$version = ([xml](Get-Content "$root/Directory.Build.props" -Raw)).Project.PropertyGroup[0].Version
$zip = Join-Path $root "Packages/Mahjong-v$version-Windows11.zip"
Write-Host "Endurance output: $work"
dotnet build "$root/Mahjong.Tests" -c Release -m:1 -p:MahjongNet48=true -p:UseSharedCompilation=false -v:q
if ($LASTEXITCODE) { throw 'Framework test build failed' }
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $work)
$exe = Join-Path $work 'Mahjong.exe'
if (!(Test-Path $exe) -or @(Get-ChildItem $work -Force).Count -ne 1) { throw 'Expected a single EXE' }
Get-FileHash $exe | Format-List
$originalPath = $env:Path
$originalRoot = $env:DOTNET_ROOT
Push-Location $work
try {
    $env:Path = "$env:SystemRoot\System32;$env:SystemRoot"
    $env:DOTNET_ROOT = "$work\absent"
    $init = Start-Process -FilePath $exe -ArgumentList '--prepare' -WorkingDirectory $work -PassThru -WindowStyle Hidden
    if (!$init.WaitForExit(30000)) { $init.Kill(); throw 'Setup timed out' }
    if ($init.ExitCode) { throw 'Setup failed' }
    & "$root/Mahjong.Tests/bin/Release/net48/Mahjong.Tests.exe" --stress-single $Count $FirstSeed $Workers 2>&1 |
        Tee-Object "$work/test.log"
    if ($LASTEXITCODE) { throw "Endurance test failed. See $work/test.log" }
} finally {
    $env:Path = $originalPath
    $env:DOTNET_ROOT = $originalRoot
    Pop-Location
}
