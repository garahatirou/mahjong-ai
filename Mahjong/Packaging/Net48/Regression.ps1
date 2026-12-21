#requires -Version 7.2
param(
    [ValidateSet('Core','Gui','Rules','Series','Voice','Scripts')]
    [string[]]$Suite = @('Core','Gui','Rules','Series'),
    [ValidateRange(1,16)][int]$Workers = 6
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$work = Join-Path $PSScriptRoot ('obj/test-' + [guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory("$work/Config")
Write-Host "4.8 regression output: $work"
dotnet build "$root/Mahjong.sln" -c Release -m:1 -p:MahjongNet48=true -p:UseSharedCompilation=false -v:q
if ($LASTEXITCODE) { throw 'Framework solution build failed' }

# Build fresh settings. No participant modules, personal settings or production logs.
$basic = 'Mahjong.BasicAI/bin/Release/net48'
[void][IO.Directory]::CreateDirectory("$work/$basic")
Copy-Item "$root/$basic/*" "$work/$basic"
Copy-Item "$root/Config/basic.json" "$work/Config"
foreach ($language in 'Python','JS') {
    $dir = "Mahjong.BasicAI.$language"
    [void][IO.Directory]::CreateDirectory("$work/$dir")
    Get-ChildItem "$root/$dir" -File -Include *.py,*.js -Recurse | Copy-Item -Destination "$work/$dir"
}
function Write-TestSettings([string]$name, [string]$mode = 'test') {
    $players = foreach ($seat in 0..3) {
        $module = 'Mahjong.BasicAI/bin/{configuration}/net48/Mahjong.BasicAI.exe'
        $arguments = @('--config','Config/basic.json')
        if ($name -eq 'human' -and $seat -eq 0) { $module = $null; $arguments = @() }
        if ($name -eq 'scripts' -and $seat -lt 2) {
            $module = @('Mahjong.BasicAI.Python/player.py','Mahjong.BasicAI.JS/player.js')[$seat]
            $arguments = @()
        }
        @{seat=$seat; module=$module; arguments=$arguments}
    }
    @{mode=$mode; response_timeout_ms=5000; players=$players} |
        ConvertTo-Json -Depth 5 | Set-Content "$work/Config/$name.json"
}
function Invoke-Test([string]$name, [string]$exe, [string[]]$parameters = @()) {
    & $exe @parameters 2>&1 | Tee-Object "$work/$name.log"
    if ($LASTEXITCODE) { throw "$name failed ($LASTEXITCODE)" }
}
$cli = "$root/Mahjong.Tests/bin/Release/net48/Mahjong.Tests.exe"
$gui = "$root/Mahjong.Gui.Tests/bin/Release/net48/Mahjong.Gui.Tests.exe"
Push-Location $work
try {
    foreach ($name in 'settings','human','scripts') { Write-TestSettings $name }
    if ('Core' -in $Suite) { Invoke-Test Core $cli }
    if ('Gui' -in $Suite) { Invoke-Test Gui $gui }
    if ('Rules' -in $Suite) { Invoke-Test Rules $cli @('--stress-rules',100,1000,$Workers) }
    if ('Scripts' -in $Suite) { Invoke-Test Scripts $cli @('--scripts') }
    if ('Voice' -in $Suite) { Invoke-Test Voice $gui @('--voice') }
    if ('Series' -in $Suite) {
        Invoke-Test Manual $gui @('--stress',5,100,'--manual')
        Set-Content Config/organizer.flag ''
        Write-TestSettings settings match
        Invoke-Test Organizer $gui @('--stress',4,101)
    }
} finally { Pop-Location }
