# Build bfsim.dll into the Unity x64 plugin folder and run the smoke test.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root "src\bfsim.cpp"
$inc = Join-Path $root "include"
$plug = Join-Path $root "..\unity\Battlefield3D\Assets\Plugins\x86_64"
New-Item -ItemType Directory -Force -Path $plug | Out-Null
$dll = Join-Path $plug "bfsim_v2.dll"
$test = Join-Path $root "bfsim_test.exe"

function Find-Gpp {
    $bundled = @(
        "C:\DevTools\Qt\Tools\mingw1510_64\bin\g++.exe",
        "C:\DevTools\Qt\Tools\mingw1310_64\bin\g++.exe"
    )
    foreach ($p in $bundled) { if (Test-Path $p) { return $p } }
    $cmd = Get-Command g++ -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $roots = @(
        "C:\DevTools",
        "C:\mingw64\bin",
        "C:\msys64\mingw64\bin"
    )
    foreach ($r in $roots) {
        if (-not (Test-Path $r)) { continue }
        $hit = Get-ChildItem -Path $r -Filter g++.exe -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($hit) { return $hit.FullName }
    }
    return $null
}

$gpp = Find-Gpp
if (-not $gpp) { throw "C:\DevTools 里没有找到 g++。" }
$env:Path = (Split-Path $gpp) + ";" + $env:Path
Write-Host "using $gpp"
& $gpp -shared -O2 -std=c++17 -DBFSIM_BUILD "-I$inc" -static-libgcc -static-libstdc++ "-Wl,--export-all-symbols" -o $dll $src
if ($LASTEXITCODE -ne 0) { throw "dll build failed" }
& $gpp -O2 -std=c++17 -DBFSIM_BUILD -DBF_STANDALONE "-I$inc" -static-libgcc -static-libstdc++ -o $test $src
if ($LASTEXITCODE -ne 0) { throw "test build failed" }
& $test
if ($LASTEXITCODE -ne 0) { throw "smoke test failed" }
Write-Host "wrote $dll"
