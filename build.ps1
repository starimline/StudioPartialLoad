param(
    [ValidateSet("KK", "KKS", "All")]
    [string]$Target = "KK",
    [string]$GameRoot = "",
    [string]$KksRoot = "",
    [switch]$Install
)

$ErrorActionPreference = "Stop"

$srcDir = Join-Path $PSScriptRoot "src"
$sharedFiles = @(Get-ChildItem -Path $srcDir -File -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName })
if (-not $sharedFiles -or $sharedFiles.Count -eq 0) { throw "No shared .cs source files found in $srcDir" }

function Resolve-KkRoot([string]$explicit) {
    if (-not [string]::IsNullOrEmpty($explicit)) { return $explicit }
    if (-not [string]::IsNullOrEmpty($env:KOIKATU_DIR)) { return $env:KOIKATU_DIR }
    $candidate = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
    if ((Test-Path (Join-Path $candidate "BepInEx\core\BepInEx.dll")) -and -not (Test-Path (Join-Path $candidate "KoikatsuSunshine.exe"))) {
        return $candidate
    }
    throw "Koikatu (KK) game directory not found. Pass -GameRoot 'C:\Path\To\Koikatu' or set `$env:KOIKATU_DIR."
}

function Resolve-KksRoot([string]$explicit) {
    if (-not [string]::IsNullOrEmpty($explicit)) { return $explicit }
    if (-not [string]::IsNullOrEmpty($env:KKS_DIR)) { return $env:KKS_DIR }
    $candidate = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
    if (Test-Path (Join-Path $candidate "KoikatsuSunshine.exe")) {
        return $candidate
    }
    throw "Koikatsu Sunshine (KKS) game directory not found. Pass -KksRoot 'C:\Path\To\KoikatuSunshine' or set `$env:KKS_DIR."
}

function Build-KK([string]$root) {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v3.5\csc.exe"
    if (-not (Test-Path $csc)) { throw "csc.exe (v3.5) not found: $csc" }

    $compatFile = Join-Path $srcDir "Compat\GameCompat.KK.cs"
    if (-not (Test-Path $compatFile)) { throw "KK compat file not found: $compatFile" }

    $out = Join-Path $PSScriptRoot "KK_StudioPartialLoad.dll"
    $refs = @(
        (Join-Path $root "BepInEx\core\BepInEx.dll"),
        (Join-Path $root "BepInEx\core\0Harmony.dll"),
        (Join-Path $root "CharaStudio_Data\Managed\Assembly-CSharp.dll"),
        (Join-Path $root "CharaStudio_Data\Managed\UnityEngine.dll"),
        (Join-Path $root "BepInEx\plugins\KK_BepisPlugins\ExtensibleSaveFormat.dll"),
        (Join-Path $root "CharaStudio_Data\Managed\UnityEngine.UI.dll")
    )
    foreach ($r in $refs) {
        if (-not (Test-Path $r)) { throw "Required KK assembly not found: $r" }
    }

    $allSrc = @($sharedFiles) + @($compatFile)
    $cscArgs = @("/nologo", "/target:library", "/codepage:65001", "/optimize+", "/filealign:512", "/warn:4", "/out:$out")
    foreach ($r in $refs) { $cscArgs += "/r:$r" }
    foreach ($f in $allSrc) { $cscArgs += $f }

    Write-Host ("[KK] Compiling " + $allSrc.Count + " source files (.NET 3.5)...")
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0) { throw "KK compilation failed ($LASTEXITCODE)" }
    Write-Host ("[KK] Built: " + $out + " (" + (Get-Item $out).Length + " bytes)")

    if ($Install) {
        $running = Get-Process -Name "CharaStudio", "Koikatu", "Koikatsu Party" -ErrorAction SilentlyContinue
        if ($running) {
            throw ("Game process is currently running (" + (($running | Select-Object -ExpandProperty ProcessName) -join ", ") + "). Close the game before -Install.")
        }
        $dst = Join-Path $root "BepInEx\plugins\KK_StudioPartialLoad.dll"
        $legacy = Join-Path $root "BepInEx\plugins\StudioPartialLoad.dll"
        if (Test-Path $legacy) {
            Write-Warning ("[KK] Legacy plugin file detected: " + $legacy + " — remove or move it out of BepInEx\plugins to avoid duplicate GUID conflict.")
        }
        Copy-Item $out $dst -Force
        Write-Host ("[KK] Installed: " + $dst)
    }
}

function Build-KKS([string]$root) {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) { throw "csc.exe (v4.0) not found: $csc" }

    $compatFile = Join-Path $srcDir "Compat\GameCompat.KKS.cs"
    if (-not (Test-Path $compatFile)) { throw "KKS compat file not found: $compatFile" }

    $managed = Join-Path $root "CharaStudio_Data\Managed"
    $out = Join-Path $PSScriptRoot "KKS_StudioPartialLoad.dll"
    $refs = @(
        (Join-Path $managed "mscorlib.dll"),
        (Join-Path $managed "netstandard.dll"),
        (Join-Path $managed "System.dll"),
        (Join-Path $managed "System.Core.dll"),
        (Join-Path $managed "System.Xml.dll"),
        (Join-Path $root "BepInEx\core\BepInEx.dll"),
        (Join-Path $root "BepInEx\core\0Harmony.dll"),
        (Join-Path $root "BepInEx\plugins\KKS_BepisPlugins\KKS_ExtensibleSaveFormat.dll"),
        (Join-Path $managed "Assembly-CSharp.dll"),
        (Join-Path $managed "UnityEngine.dll"),
        (Join-Path $managed "UnityEngine.CoreModule.dll"),
        (Join-Path $managed "UnityEngine.UI.dll"),
        (Join-Path $managed "UnityEngine.UIModule.dll"),
        (Join-Path $managed "UnityEngine.IMGUIModule.dll"),
        (Join-Path $managed "UnityEngine.InputLegacyModule.dll"),
        (Join-Path $managed "UnityEngine.TextRenderingModule.dll"),
        (Join-Path $managed "UnityEngine.AssetBundleModule.dll"),
        (Join-Path $managed "UnityEngine.PhysicsModule.dll"),
        (Join-Path $managed "UnityEngine.AnimationModule.dll"),
        (Join-Path $managed "UnityEngine.ImageConversionModule.dll")
    )
    foreach ($r in $refs) {
        if (-not (Test-Path $r)) { throw "Required KKS assembly not found: $r" }
    }

    $allSrc = @($sharedFiles) + @($compatFile)
    $cscArgs = @("/nologo", "/nostdlib+", "/noconfig", "/target:library", "/codepage:65001", "/optimize+", "/filealign:512", "/warn:4", "/out:$out")
    foreach ($r in $refs) { $cscArgs += "/r:$r" }
    foreach ($f in $allSrc) { $cscArgs += $f }

    Write-Host ("[KKS] Compiling " + $allSrc.Count + " source files (.NET 4.x / Unity 2019.4)...")
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0) { throw "KKS compilation failed ($LASTEXITCODE)" }
    Write-Host ("[KKS] Built: " + $out + " (" + (Get-Item $out).Length + " bytes)")

    if ($Install) {
        $running = Get-Process -Name "CharaStudio", "KoikatsuSunshine", "KoikatsuSunshine_VR" -ErrorAction SilentlyContinue
        if ($running) {
            throw ("Game process is currently running (" + (($running | Select-Object -ExpandProperty ProcessName) -join ", ") + "). Close the game before -Install.")
        }
        $dst = Join-Path $root "BepInEx\plugins\KKS_StudioPartialLoad.dll"
        Copy-Item $out $dst -Force
        Write-Host ("[KKS] Installed: " + $dst)
    }
}

if ($Target -eq "KK" -or $Target -eq "All") {
    $kkDir = Resolve-KkRoot $GameRoot
    Build-KK $kkDir
}

if ($Target -eq "KKS" -or $Target -eq "All") {
    $kksDir = Resolve-KksRoot $KksRoot
    Build-KKS $kksDir
}
