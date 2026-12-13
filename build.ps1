param(
    [string]$GameRoot = "",
    [switch]$Install
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrEmpty($GameRoot)) {
    if (-not [string]::IsNullOrEmpty($env:KOIKATU_DIR)) {
        $GameRoot = $env:KOIKATU_DIR
    } else {
        $candidate = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
        if (Test-Path (Join-Path $candidate "BepInEx\core\BepInEx.dll")) {
            $GameRoot = $candidate
        } else {
            throw "Koikatu game directory not found. Pass -GameRoot 'C:\Path\To\Koikatu' or set `$env:KOIKATU_DIR."
        }
    }
}

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v3.5\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe (v3.5) not found: $csc" }

$srcDir = Join-Path $PSScriptRoot "src"
$srcFiles = Get-ChildItem -Path $srcDir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }
if (-not $srcFiles -or $srcFiles.Count -eq 0) { throw "No .cs source files found in $srcDir" }

$out = Join-Path $PSScriptRoot "StudioPartialLoad.dll"

$refs = @(
    (Join-Path $GameRoot "BepInEx\core\BepInEx.dll"),
    (Join-Path $GameRoot "BepInEx\core\0Harmony.dll"),
    (Join-Path $GameRoot "CharaStudio_Data\Managed\Assembly-CSharp.dll"),
    (Join-Path $GameRoot "CharaStudio_Data\Managed\UnityEngine.dll"),
    (Join-Path $GameRoot "BepInEx\plugins\KK_BepisPlugins\ExtensibleSaveFormat.dll"),
    (Join-Path $GameRoot "CharaStudio_Data\Managed\UnityEngine.UI.dll")
)

foreach ($r in $refs) {
    if (-not (Test-Path $r)) { throw "Required assembly not found: $r" }
}

$cscArgs = @("/nologo", "/target:library", "/codepage:65001", "/optimize+", "/filealign:512", "/warn:4", "/out:$out")
foreach ($r in $refs) { $cscArgs += "/r:$r" }
foreach ($f in $srcFiles) { $cscArgs += $f }

Write-Host ("Compiling " + $srcFiles.Count + " source files...")
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)" }

Write-Host "Built: $out"

if ($Install) {
    $running = Get-Process -Name "CharaStudio", "Koikatu", "Koikatsu Party" -ErrorAction SilentlyContinue
    if ($running) {
        throw ("Game process is currently running (" + (($running | Select-Object -ExpandProperty ProcessName) -join ", ") + "). Close the game before -Install.")
    }
    $dst = Join-Path $GameRoot "BepInEx\plugins\StudioPartialLoad.dll"
    Copy-Item $out $dst -Force
    Write-Host "Installed: $dst"
}
