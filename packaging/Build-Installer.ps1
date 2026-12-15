<#
.SYNOPSIS
  Builds the direct-download installers: RoboMouse-Setup (app + desktop service) and
  RoboMouse-Service-Setup (service only, for people using the Microsoft Store app).

.DESCRIPTION
  Publishes the app, the service and the helper as Native AOT win-x64 (needs the Visual Studio C++
  build tools) and compiles packaging\installer\RoboMouse.iss with Inno Setup 6.

  The service only accepts the Store app when it is told that app's package family name, which is
  derived here from the same Partner Center identity Build-Msix.ps1 uses. Without it the
  service-only installer would install a service nothing can talk to, so it is skipped.

.PARAMETER Stage
  Publish  only publish the binaries into artifacts\installer-stage
  Compile  only compile the installers from an existing stage folder
  All      both (default)
  CI runs the two halves separately so the binaries can be code-signed in between; the installers
  themselves are signed after Compile.
.PARAMETER Version
  Three-part version, the same one the app is built with.
.PARAMETER WithVbCable
  Bundle the standard VB-Audio VB-CABLE package as an optional interactive receiver setup.
  Compile downloads the pinned archive when it is missing from the output directory.
.PARAMETER MicrophoneDriver
  Optional signed driver package directory. Compile or All requires an x64 VS developer shell.
.PARAMETER PackageName
  Identity Name from Partner Center (defaults to $env:STORE_PACKAGE_NAME).
.PARAMETER Publisher
  Publisher from Partner Center, e.g. CN=1A2B3C4D-... (defaults to $env:STORE_PUBLISHER).

.EXAMPLE
  .\packaging\Build-Installer.ps1 -Version 1.1.0
#>
[CmdletBinding()]
param(
    [ValidateSet("All", "Publish", "Compile")]
    [string]$Stage = "All",
    [string]$Version = "1.0.0",
    [string]$PackageName = $env:STORE_PACKAGE_NAME,
    [string]$Publisher = $env:STORE_PUBLISHER,
    [string]$MicrophoneDriver,
    [switch]$WithVbCable,
    [string]$Output = "artifacts"
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")

# Package family name = <Identity Name>_<publisher id>, where the publisher id is the first 8 bytes of
# SHA-256 over the UTF-16LE publisher string, written as 13 characters of Crockford-style base32.
function Get-PackageFamilyName([string]$Name, [string]$PublisherName) {
    $hash = [System.Security.Cryptography.SHA256]::Create().ComputeHash([System.Text.Encoding]::Unicode.GetBytes($PublisherName))
    $bits = (($hash[0..7] | ForEach-Object { [Convert]::ToString($_, 2).PadLeft(8, '0') }) -join '') + '0'
    $alphabet = '0123456789abcdefghjkmnpqrstvwxyz'
    $id = -join (0..12 | ForEach-Object { $alphabet[[Convert]::ToInt32($bits.Substring($_ * 5, 5), 2)] })
    return "${Name}_$id"
}

# Guard the one piece of this nobody can eyeball: Microsoft's own publisher id is well known.
$check = Get-PackageFamilyName "x" "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"
if ($check -ne "x_8wekyb3d8bbwe") { throw "Package family name derivation is wrong (got $check)." }

$stageDir = Join-Path $root "artifacts\installer-stage"
$outDir = Join-Path $root $Output
New-Item $outDir -ItemType Directory -Force | Out-Null

if ($Stage -ne "Compile") {
    if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
    $targets = @{ 'RoboMouse.App' = 'app'; 'RoboMouse.Service' = 'service'; 'RoboMouse.Helper' = 'service' }
    foreach ($project in $targets.Keys) {
        $dest = Join-Path $stageDir $targets[$project]
        Write-Host "Publishing $project (Native AOT win-x64)..."
        dotnet publish (Join-Path $root "src\$project") -c Release -r win-x64 -o $dest -p:Version=$Version
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish $project failed" }
    }
    Get-ChildItem $stageDir -Recurse -Filter *.pdb | Remove-Item
    if ($Stage -eq "Publish") { return }
}
if (-not (Test-Path (Join-Path $stageDir "service\RoboMouse.Service.exe"))) {
    throw "Nothing staged at $stageDir. Run with -Stage Publish (or All) first."
}

$iscc = @(
    (Get-Command iscc.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source),
    (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
    (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe"),
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found. Install it from https://jrsoftware.org/isdl.php or 'choco install innosetup'." }

$family = if ($PackageName -and $Publisher) { Get-PackageFamilyName $PackageName $Publisher } else { $null }
$common = @("/Qp", "/DAppVersion=$Version", "/DStageDir=$stageDir", "/DOutputDir=$outDir")
$script = Join-Path $PSScriptRoot "installer\RoboMouse.iss"

Write-Host "Compiling RoboMouse-Setup-$Version.exe..."
$full = $common
if ($MicrophoneDriver) {
    $driver = (Resolve-Path $MicrophoneDriver).Path
    foreach ($ext in 'inf', 'cat', 'sys') {
        if (!(Test-Path -LiteralPath "$driver\RoboMouseMic.$ext" -PathType Leaf)) {
            throw "Missing RoboMouseMic.$ext in $driver"
        }
    }
    if (!(Get-AuthenticodeSignature "$driver\RoboMouseMic.cat").SignerCertificate) {
        throw "The microphone driver catalog must be signed."
    }
    $helper = Join-Path $stageDir "MicrophoneSetup.exe"
    cl.exe /nologo /O2 /W4 /WX /EHsc /MT "/Fo$stageDir\MicrophoneSetup.obj" "/Fe$helper" "$PSScriptRoot\installer\MicrophoneSetup.cpp"
    if ($LASTEXITCODE) { throw "Microphone setup helper compilation failed" }
    $full += "/DMicrophoneDriver=$driver"
}
if ($WithVbCable) {
    $archive = Join-Path $outDir "VBCABLE_Driver_Pack46.zip"
    $expected = "BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90"
    if (!(Test-Path -LiteralPath $archive)) {
        $url = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip"
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile "$archive.tmp"
        if ((Get-FileHash "$archive.tmp").Hash -ne $expected) { throw "Unexpected VB-CABLE download" }
        Move-Item -LiteralPath "$archive.tmp" -Destination $archive
    }
    if ((Get-FileHash $archive).Hash -ne $expected) { throw "Unexpected VB-CABLE package at $archive" }
    $cable = Join-Path $stageDir ("VB-CABLE-" + [guid]::NewGuid())
    Expand-Archive -LiteralPath $archive -DestinationPath $cable
    $full += "/DVbCableDir=$cable"
}
if ($family) { $full += "/DPackageFamily=$family" }
& $iscc @full $script
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed for the full installer" }

if ($family) {
    Write-Host "Compiling RoboMouse-Service-Setup-$Version.exe (Store app: $family)..."
    & $iscc @common "/DServiceOnly" "/DPackageFamily=$family" $script
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed for the service-only installer" }
} else {
    Write-Warning "STORE_PACKAGE_NAME / STORE_PUBLISHER are not set, so the service-only installer (for Store users) was skipped."
}

Get-ChildItem $outDir -Filter "RoboMouse-*Setup-$Version.exe" | ForEach-Object {
    "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name
} | Tee-Object -FilePath (Join-Path $outDir "SHA256SUMS.txt")
