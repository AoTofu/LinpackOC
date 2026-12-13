<#
  Builds the installer: dist\LinpackOC-Setup-<version>.exe

    .\build.ps1                       # build everything
    .\build.ps1 -SkipEngine           # reuse engine\linpack-engine.exe
    .\build.ps1 -SignThumbprint ABC.. # also sign the exes and the installer with a code-signing certificate

  Needs: Visual Studio (C++ build tools), .NET 10 SDK, Inno Setup 6.
  The version number comes from <Version> in app\LinpackOC.csproj.
#>
param(
    [switch]$SkipEngine,
    [string]$SignThumbprint = $env:LINPACKOC_SIGN_THUMBPRINT,
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location $root

[xml]$proj = Get-Content "$root\app\LinpackOC.csproj"
$version = ($proj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Version in LinpackOC.csproj must look like 1.2.3, not '$version'" }
Write-Host "Linpack OC $version"

function Find-Tool([string[]]$candidates) {
    foreach ($c in $candidates) { if ($c -and (Test-Path $c)) { return $c } }
    return $null
}

# ---- 0. OpenBLAS: the official release build, checked against a known hash
$openblas = "$root\engine\libopenblas.dll"
$openblasHash = '0486735C359A67419D8832E3C40E2837F8762BAEBCDF4B62D3B18C91F9ECE12E'   # bin\libopenblas.dll of OpenBLAS-0.3.34-x64.zip
if (-not (Test-Path $openblas)) {
    $zip = "$env:TEMP\OpenBLAS-0.3.34-x64.zip"
    Write-Host 'Downloading OpenBLAS 0.3.34'
    Invoke-WebRequest 'https://github.com/OpenMathLib/OpenBLAS/releases/download/v0.3.34/OpenBLAS-0.3.34-x64.zip' -OutFile $zip
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($zip)
    try { [IO.Compression.ZipFileExtensions]::ExtractToFile(($z.Entries | Where-Object FullName -eq 'bin/libopenblas.dll'), $openblas, $true) }
    finally { $z.Dispose(); Remove-Item $zip }
}
if ((Get-FileHash $openblas).Hash -ne $openblasHash) { Remove-Item $openblas; throw 'libopenblas.dll does not match the official OpenBLAS 0.3.34 release.' }

# ---- 0b. PYPrime 2.2: the official Windows build, checked against a known hash. Only the files it
# needs are kept: numpy (used just to average the runs, which the app does itself) is left out.
$pyprime = "$root\engine\pyprime"
$pyprimeHash = 'C46CB24393538503BAD2768C0AFD024600BBAE8FB8B692ED07FE4A38FE3FB40E'   # PYPrime.2.2.Windows.zip
$pyprimeFiles = 'PYPrime.exe', 'python38.dll', 'python38.zip', '_ctypes.pyd', 'libffi-7.dll', 'vcruntime140.dll'
if (@($pyprimeFiles | Where-Object { -not (Test-Path "$pyprime\$_") }).Count -gt 0) {
    $zip = "$env:TEMP\PYPrime.2.2.Windows.zip"
    Write-Host 'Downloading PYPrime 2.2'
    Invoke-WebRequest 'https://github.com/mbntr/PYPrime-2.x/releases/download/2.2/PYPrime.2.2.Windows.zip' -OutFile $zip
    if ((Get-FileHash $zip).Hash -ne $pyprimeHash) { Remove-Item $zip; throw 'PYPrime.2.2.Windows.zip does not match the official release.' }
    New-Item -ItemType Directory -Force $pyprime | Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($f in $pyprimeFiles) { [IO.Compression.ZipFileExtensions]::ExtractToFile(($z.Entries | Where-Object FullName -eq "amd64/$f"), "$pyprime\$f", $true) }
        [IO.Compression.ZipFileExtensions]::ExtractToFile(($z.Entries | Where-Object FullName -eq 'LICENSE.txt'), "$pyprime\LICENSE.txt", $true)
    }
    finally { $z.Dispose(); Remove-Item $zip }
}

# ---- 1. engine (MSVC, static runtime: no Visual C++ redistributable needed)
if (-not $SkipEngine) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { throw 'Visual Studio with the C++ build tools was not found.' }
    $obj = "$root\engine\obj"
    New-Item -ItemType Directory -Force $obj | Out-Null
    $v = $version.Split('.')
    Set-Content "$obj\version.h" "#define VER $($v[0]),$($v[1]),$($v[2]),0`r`n#define VERSTR `"$version`"" -Encoding ascii
    $cmd = "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && cd /d `"$root\engine`" " +
           "&& rc /nologo /i obj /fo obj\engine.res engine.rc " +
           "&& cl /nologo /O2 /MT /W3 /std:c11 /D_CRT_SECURE_NO_WARNINGS engine.c obj\engine.res /Foobj\ /Felinpack-engine.exe /link winmm.lib advapi32.lib"
    cmd /c $cmd
    if ($LASTEXITCODE) { throw 'Engine build failed.' }
}

# ---- 2. third-party notices, from the license files of what is actually shipped
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$env:USERPROFILE\.nuget\packages" }
$assets = Get-Content "$root\app\obj\project.assets.json" -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json
$sections = [System.Collections.Generic.List[string]]::new()
$sections.Add(@"
Linpack OC $version - third-party notices

Linpack OC includes the following third-party software. Each is distributed under its own
license, reproduced below.

  OpenBLAS 0.3.34 (libopenblas.dll, official x64 release)   BSD 3-Clause License
  LAPACK (part of libopenblas.dll)                          modified BSD License
  .NET runtime                                              MIT License
  Windows App SDK                                           Microsoft Software License Terms
  PYPrime 2.2 (official Windows build, unmodified)          MIT License
  Python 3.8 runtime (part of PYPrime)                      Python Software Foundation License
  libffi (part of PYPrime)                                  MIT License
  Visual C++ runtime vcruntime140.dll (part of PYPrime)     Microsoft Visual C++ redistributable
"@)
$sections.Add("==== OpenBLAS ====`r`n`r`n" + (Get-Content "$root\licenses\OpenBLAS-LICENSE.txt" -Raw))
$sections.Add("==== LAPACK ====`r`n`r`n" + (Get-Content "$root\licenses\LAPACK-LICENSE.txt" -Raw))
$sections.Add("==== PYPrime 2.2 (https://github.com/mbntr/PYPrime-2.x) ====`r`n`r`n" + (Get-Content "$root\licenses\PYPrime-LICENSE.txt" -Raw))
$sections.Add("==== Python 3.8 ====`r`n`r`n" + (Get-Content "$root\licenses\Python-3.8-LICENSE.txt" -Raw))
$sections.Add("==== libffi ====`r`n`r`n" + (Get-Content "$root\licenses\libffi-LICENSE.txt" -Raw))
$runtime = Get-ChildItem "$nuget\microsoft.netcore.app.runtime.win-x64" -Directory -ErrorAction SilentlyContinue |
           Sort-Object { [version]($_.Name -replace '-.*$', '') } | Select-Object -Last 1
foreach ($f in 'LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT') {
    if ($runtime -and (Test-Path "$($runtime.FullName)\$f")) { $sections.Add("==== .NET runtime: $f ====`r`n`r`n" + (Get-Content "$($runtime.FullName)\$f" -Raw)) }
}
foreach ($pkg in 'microsoft.windowsappsdk.winui', 'microsoft.windowsappsdk.foundation', 'microsoft.windowsappsdk.base', 'microsoft.windowsappsdk.interactiveexperiences') {
    $ver = if ($assets) { ($assets.libraries.PSObject.Properties.Name | Where-Object { $_ -like "$pkg/*" } | Select-Object -First 1) -replace '^.*/', '' }
    if (-not $ver) { continue }
    foreach ($f in 'license.txt', 'NOTICE.txt') {
        $p = "$nuget\$pkg\$ver\$f"
        if (Test-Path $p) { $sections.Add("==== $pkg $ver : $f ====`r`n`r`n" + (Get-Content $p -Raw)) }
    }
}
[IO.File]::WriteAllText("$root\THIRD-PARTY-NOTICES.txt", ($sections -join "`r`n`r`n"), [Text.UTF8Encoding]::new($true))

# ---- 3. app, self-contained: runs without installing .NET or the Windows App SDK
$stage = "$root\build\app"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
dotnet publish "$root\app\LinpackOC.csproj" -c Release -nologo -o $stage
if ($LASTEXITCODE) { throw 'dotnet publish failed.' }
Remove-Item "$stage\*.pdb" -ErrorAction SilentlyContinue
foreach ($f in 'LinpackOC.exe', 'LinpackOC.pri', 'engine\linpack-engine.exe', 'engine\libopenblas.dll', 'engine\pyprime\PYPrime.exe', 'engine\pyprime\python38.zip', 'THIRD-PARTY-NOTICES.txt') {
    if (-not (Test-Path "$stage\$f")) { throw "Missing from the published app: $f" }
}

# ---- 4. optional code signing (avoids most SmartScreen and antivirus warnings)
$signtool = $null
if ($SignThumbprint) {
    $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" | Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
    if (-not $signtool) { throw 'signtool.exe was not found (Windows SDK).' }
    & $signtool sign /sha1 $SignThumbprint /fd sha256 /tr $TimestampUrl /td sha256 "$stage\LinpackOC.exe" "$stage\engine\linpack-engine.exe"
    if ($LASTEXITCODE) { throw 'Signing failed.' }
}

# ---- 5. installer
$iscc = Find-Tool @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe")
if (-not $iscc) { throw 'Inno Setup 6 (ISCC.exe) was not found.' }
$isccArgs = @("/DAppVersion=$version", "/DStageDir=$stage", "/O$root\dist", "$root\installer\LinpackOC.iss")
if ($signtool) {
    $isccArgs = @("/DSign", "/Ssigntool=`"$signtool`" sign /sha1 $SignThumbprint /fd sha256 /tr $TimestampUrl /td sha256 `$f") + $isccArgs
}
& $iscc /Q @isccArgs
if ($LASTEXITCODE) { throw 'Inno Setup failed.' }

$setup = Get-Item "$root\dist\LinpackOC-Setup-$version.exe"
$hash = (Get-FileHash $setup.FullName -Algorithm SHA256).Hash
Set-Content "$($setup.FullName).sha256" "$hash  $($setup.Name)" -Encoding ascii
Write-Host ("Built {0} ({1:N1} MB)`nSHA-256 {2}" -f $setup.FullName, ($setup.Length / 1MB), $hash)
