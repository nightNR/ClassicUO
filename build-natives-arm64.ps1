#requires -Version 5.1
<#
.SYNOPSIS
    Builds the Windows ARM64 native runtime deps of cuo.dll into external/arm64/.

.DESCRIPTION
    external/x64/ holds prebuilt x64 natives (SDL3, FNA3D, FAudio, libtheorafile, zlib).
    Windows on ARM (e.g. Parallels on Apple Silicon) can run those only under x64 emulation,
    so this script produces native ARM64 equivalents:

        SDL3.dll          official libsdl-org release (SDL3-devel-<ver>-VC.zip, lib/arm64)
        FAudio.dll        built from external/FNA/lib/FAudio   (CMake + Ninja, static CRT)
        FNA3D.dll         built from external/FNA/lib/FNA3D    (CMake + Ninja, static CRT)
        libtheorafile.dll built from external/FNA/lib/Theorafile (cl, static CRT, generic C)
        zlib.dll          built from zlib <ver> source          (CMake + Ninja, static CRT)

    Everything we compile uses the static CRT (/MT), so the ARM64 set has no VCRUNTIME140.dll
    dependency (the x64 zlib.dll does - see phoenix scripts/build-client.ps1).

    The result is committed like external/x64; rerun only when bumping FNA/SDL/zlib.

.NOTES
    Needs the Visual Studio C++ ARM64 build tools
    (component Microsoft.VisualStudio.Component.VC.Tools.ARM64), CMake and Ninja on PATH
    (or in ~/.cmake-deps), and network access for the two pinned downloads.
#>
[CmdletBinding()]
param(
    [string]$WorkDir = (Join-Path $PSScriptRoot 'obj/natives-arm64')
)

$ErrorActionPreference = 'Stop'

$SdlVersion = '3.4.14'
$SdlSha256  = '2fe279e70d426e9c644b625acb3083eb3cfb263a92f2c5718aff18d24a8b6e96'
$ZlibVersion = '1.3.1'
$ZlibSha256  = '9a93b2b7dfdac77ceba5a558a580e74667dd6fede4585b91eefb60f03b72df23'

$repo   = $PSScriptRoot
$fnaLib = Join-Path $repo 'external/FNA/lib'
$outDir = Join-Path $repo 'external/arm64'

function Step($m) { Write-Host "==> $m" -ForegroundColor Cyan }
function Check($m) { if ($LASTEXITCODE -ne 0) { throw "$m (exit $LASTEXITCODE)" } }

function Get-Pinned($url, $sha, $dest) {
    if (-not (Test-Path $dest)) {
        Step "download $url"
        Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing
    }
    $actual = (Get-FileHash $dest -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $sha) { Remove-Item $dest -Force; throw "SHA256 mismatch for $dest`n  expected $sha`n  actual   $actual" }
}

# --- toolchain: import the x64-hosted ARM64 cross environment from vcvarsall -------------------
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.ARM64 -property installationPath
if (-not $vsPath) { throw 'No Visual Studio with the C++ ARM64 build tools (Microsoft.VisualStudio.Component.VC.Tools.ARM64).' }
$vcvars = Join-Path $vsPath 'VC\Auxiliary\Build\vcvarsall.bat'
Step "vcvarsall x64_arm64 ($vsPath)"
cmd /c "`"$vcvars`" x64_arm64 >nul && set" | ForEach-Object {
    if ($_ -match '^([^=]+)=(.*)$') { Set-Item -Path "env:$($Matches[1])" -Value $Matches[2] }
}
foreach ($extra in "$HOME\.cmake-deps\cmake\win\x64\bin", "$HOME\.cmake-deps\ninja\win\x64") {
    if (Test-Path $extra) { $env:PATH = "$extra;$env:PATH" }
}
foreach ($tool in 'cl', 'link', 'cmake', 'ninja') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool not found on PATH" }
}

New-Item -ItemType Directory -Force -Path $WorkDir, $outDir | Out-Null

# Common CMake args: Release, static CRT, ARM64 cross via the vcvars cl.
$cmakeCommon = @(
    '-G', 'Ninja',
    '-DCMAKE_BUILD_TYPE=Release',
    '-DCMAKE_C_COMPILER=cl', '-DCMAKE_CXX_COMPILER=cl',
    '-DCMAKE_SYSTEM_NAME=Windows', '-DCMAKE_SYSTEM_PROCESSOR=ARM64',
    '-DCMAKE_POLICY_DEFAULT_CMP0091=NEW',
    '-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded',
    '-DCMAKE_POLICY_VERSION_MINIMUM=3.5'
)

function Build-CMake($name, $src, $extraArgs) {
    $ErrorActionPreference = 'Continue'   # PS 5.1: native stderr (warnings) must not throw; exit codes are checked
    $bld = Join-Path $WorkDir "build-$name"
    if (Test-Path $bld) { Remove-Item $bld -Recurse -Force }
    Step "cmake $name"
    & cmake -S $src -B $bld @cmakeCommon @extraArgs 2>&1 | ForEach-Object { Write-Host "$_" }; Check "cmake configure $name failed"
    & cmake --build $bld --config Release 2>&1 | ForEach-Object { Write-Host "$_" }; Check "cmake build $name failed"
    return $bld
}

# --- SDL3 (official prebuilt arm64) -----------------------------------------------------------
$sdlZip = Join-Path $WorkDir "SDL3-devel-$SdlVersion-VC.zip"
Get-Pinned "https://github.com/libsdl-org/SDL/releases/download/release-$SdlVersion/SDL3-devel-$SdlVersion-VC.zip" $SdlSha256 $sdlZip
$sdlRoot = Join-Path $WorkDir "SDL3-$SdlVersion"
if (-not (Test-Path $sdlRoot)) { Expand-Archive $sdlZip -DestinationPath $WorkDir -Force }
$sdlInc = (Join-Path $sdlRoot 'include') -replace '\\', '/'
$sdlLib = (Join-Path $sdlRoot 'lib/arm64/SDL3.lib') -replace '\\', '/'
Copy-Item (Join-Path $sdlRoot 'lib/arm64/SDL3.dll') $outDir -Force

$sdlVars = @("-DSDL3_INCLUDE_DIRS=$sdlInc", "-DSDL3_LIBRARIES=$sdlLib")

# --- FAudio / FNA3D ---------------------------------------------------------------------------
$b = Build-CMake 'FAudio' (Join-Path $fnaLib 'FAudio') $sdlVars
Copy-Item (Join-Path $b 'FAudio.dll') $outDir -Force

$b = Build-CMake 'FNA3D' (Join-Path $fnaLib 'FNA3D') $sdlVars
Copy-Item (Join-Path $b 'FNA3D.dll') $outDir -Force

# --- zlib (exports zlib1 API as zlib.dll - ClassicUO P/Invokes "zlib") --------------------------
$zTar = Join-Path $WorkDir "zlib-$ZlibVersion.tar.gz"
Get-Pinned "https://github.com/madler/zlib/releases/download/v$ZlibVersion/zlib-$ZlibVersion.tar.gz" $ZlibSha256 $zTar
$zSrc = Join-Path $WorkDir "zlib-$ZlibVersion"
if (-not (Test-Path $zSrc)) { tar -xzf $zTar -C $WorkDir; Check 'zlib extract failed' }
$b = Build-CMake 'zlib' $zSrc @('-DZLIB_BUILD_EXAMPLES=OFF')
$zDll = Get-ChildItem $b -Filter 'zlib*.dll' | Where-Object Name -notmatch 'd\.dll$' | Select-Object -First 1
if (-not $zDll) { throw "zlib build produced no dll in $b" }
Copy-Item $zDll.FullName (Join-Path $outDir 'zlib.dll') -Force

# --- Theorafile (generic C path; no ARM asm, video playback only) -----------------------------
# libvorbis os.h picks its SSE2 vorbis_ftoi for any MSVC _WIN64, ARM64 included; MSVC's soft
# intrinsics (USE_SOFT_INTRINSICS + intrin.h force-included + softintrin.lib) make that path compile on ARM64 unpatched.
$tf = Join-Path $fnaLib 'Theorafile'
$tfBld = Join-Path $WorkDir 'build-theorafile'
if (Test-Path $tfBld) { Remove-Item $tfBld -Recurse -Force }
New-Item -ItemType Directory -Force -Path $tfBld | Out-Null
$tfSrc = @('theorafile.c') +
    (@('bitwise', 'framing') | ForEach-Object { "lib/ogg/$_.c" }) +
    (@('analysis', 'bitrate', 'block', 'codebook', 'envelope', 'floor0', 'floor1', 'vinfo', 'lookup', 'lpc', 'lsp',
       'mapping0', 'mdct', 'psy', 'registry', 'res0', 'sharedbook', 'smallft', 'synthesis', 'window') | ForEach-Object { "lib/vorbis/$_.c" }) +
    (@('apiwrapper', 'bitpack', 'decapiwrapper', 'decinfo', 'decode', 'dequant', 'fragment', 'huffdec', 'idct', 'tinfo',
       'internal', 'quant', 'state') | ForEach-Object { "lib/theora/$_.c" })
Step 'cl libtheorafile'
Push-Location $tfBld
try {
    $ErrorActionPreference = 'Continue'
    & cl /nologo /O2 /MT /LD /W0 /D_WINDLL /D_CRT_SECURE_NO_WARNINGS /DUSE_SOFT_INTRINSICS /FIintrin.h `
        "/I$tf" "/I$tf/lib" "/I$tf/lib/ogg" "/I$tf/lib/vorbis" "/I$tf/lib/theora" `
        ($tfSrc | ForEach-Object { Join-Path $tf $_ }) /Fe:libtheorafile.dll /link /MACHINE:ARM64 softintrin.lib
    Check 'libtheorafile build failed'
} finally { Pop-Location; $ErrorActionPreference = 'Stop' }
Copy-Item (Join-Path $tfBld 'libtheorafile.dll') $outDir -Force

# --- verify: every dll is ARM64 and none needs the VC runtime ---------------------------------
Step "verify $outDir"
foreach ($f in Get-ChildItem $outDir -Filter '*.dll') {
    $bytes = [IO.File]::ReadAllBytes($f.FullName)
    $machine = [BitConverter]::ToUInt16($bytes, [BitConverter]::ToInt32($bytes, 0x3c) + 4)
    if ($machine -ne 0xAA64) { throw ("{0}: machine 0x{1:X4}, expected ARM64 (0xAA64)" -f $f.Name, $machine) }
    $imports = (& dumpbin /nologo /dependents $f.FullName) -match '^\s+\S+\.dll\s*$' | ForEach-Object { $_.Trim() }
    $crt = $imports | Where-Object { $_ -match '^(vcruntime|msvcp)\d' }
    if ($crt) { throw "$($f.Name) depends on the VC runtime: $($crt -join ', ')" }
    Write-Host ("    {0,-18} ARM64  imports: {1}" -f $f.Name, ($imports -join ', '))
}
Write-Host "==> ARM64 natives ready in $outDir" -ForegroundColor Green
