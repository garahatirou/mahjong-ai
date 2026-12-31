$ErrorActionPreference = 'Stop'
$version = '3.14.11'
$root = Join-Path $PSScriptRoot 'obj/python-android'
$packages = @(
    @{ Abi = 'arm64-v8a'; Arch = 'aarch64'; Archive = 'arm64'; Hash = '7D4EE7897A964D7045A4F0938D19491583A5E747165D69AD25DFA038189E8AB4' },
    @{ Abi = 'x86_64'; Arch = 'x86_64'; Archive = 'x64'; Hash = '01B813A6500A0408A5294883DEC293CCD8AFF1C8A906E4701AA097176C4B0CD0' }
)
New-Item -ItemType Directory -Force $root | Out-Null
foreach ($package in $packages) {
    $destination = Join-Path $root $package.Abi
    $marker = Join-Path $destination "$version.ready"
    if (Test-Path $marker) { continue }
    $archive = Join-Path $root ($package.Archive + '.tar.gz')
    if (!(Test-Path $archive)) {
        Invoke-WebRequest "https://www.python.org/ftp/python/$version/python-$version-$($package.Arch)-linux-android.tar.gz" -OutFile $archive -UseBasicParsing
    }
    if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne $package.Hash) {
        throw "Python archive checksum mismatch: $archive"
    }
    $unpack = Join-Path $root ($package.Abi + '-source')
    New-Item -ItemType Directory -Force $unpack, $destination | Out-Null
    tar -xf $archive -C $unpack './prefix/lib/python3.14' './prefix/lib/libpython3.14.so' './prefix/lib/libcrypto_python.so' './prefix/lib/libssl_python.so' './prefix/lib/libsqlite3_python.so'
    if ($LASTEXITCODE -ne 0) { throw 'Python archive extraction failed' }
    Copy-Item "$unpack/prefix/lib/libpython3.14.so", "$unpack/prefix/lib/lib*_python.so" $destination -Force
    $stdlib = Join-Path $destination 'stdlib.zip'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path $stdlib) { Remove-Item -LiteralPath $stdlib }
    [System.IO.Compression.ZipFile]::CreateFromDirectory("$unpack/prefix/lib/python3.14", $stdlib)
    Set-Content -LiteralPath $marker -Value $version
}
$sample = Join-Path $root 'basic-ai'
New-Item -ItemType Directory -Force $sample | Out-Null
Copy-Item "$PSScriptRoot/../Mahjong.BasicAI.Python/android_player.py" "$sample/player.py" -Force
Copy-Item "$PSScriptRoot/../Mahjong.BasicAI.Python/strategy.py", "$PSScriptRoot/../Mahjong.BasicAI.Python/mahjong.py", "$PSScriptRoot/../Config/basic.json" $sample -Force
$sampleZip = Join-Path $root 'basic-ai.zip'
if (Test-Path $sampleZip) { Remove-Item -LiteralPath $sampleZip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($sample, $sampleZip)
