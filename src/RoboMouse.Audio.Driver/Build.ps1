# Run in an x64 Developer PowerShell for VS 2022.
$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    $revision = "bc620750290b6bd463a8168ade5e54255ab9cac7"
    $version = "10.0.26100.6584"
    $hash = "C393D03DFB640B5C92F546B32F6770EF68CD3AAF691956E7D66D8E2C28A1B55E"
    New-Item -ItemType Directory -Force obj | Out-Null
    if (!(Test-Path obj/upstream/.git)) {
        git init -q obj/upstream
        if ($LASTEXITCODE) { throw "Cannot initialize sample checkout" }
        git -C obj/upstream sparse-checkout set audio/sysvad
        if ($LASTEXITCODE) { throw "Cannot configure sparse checkout" }
    }
    if ((git -C obj/upstream rev-parse --verify -q HEAD) -ne $revision) {
        git -C obj/upstream config remote.origin.url https://github.com/microsoft/Windows-driver-samples.git
        git -C obj/upstream config remote.origin.promisor true
        git -C obj/upstream config remote.origin.partialclonefilter blob:none
        git -C obj/upstream fetch --depth=1 --filter=blob:none origin $revision
        if ($LASTEXITCODE) { throw "Cannot fetch SysVAD" }
        git -C obj/upstream checkout -q --detach $revision
        if ($LASTEXITCODE) { throw "Cannot check out SysVAD" }
    }
    if (!(Test-Path obj/wdk.nupkg)) {
        curl.exe -fSL --retry 3 "https://api.nuget.org/v3-flatcontainer/microsoft.windows.wdk.x64/$version/microsoft.windows.wdk.x64.$version.nupkg" -o obj/wdk.tmp
        if ($LASTEXITCODE) { throw "Cannot download WDK" }
        Move-Item obj/wdk.tmp obj/wdk.nupkg
    }
    if ((Get-FileHash obj/wdk.nupkg).Hash -ne $hash) { throw "Unexpected WDK checksum" }
    tar.exe -xf obj/wdk.nupkg -C obj c
    if ($LASTEXITCODE) { throw "Cannot extract WDK" }
    python prepare.py obj/upstream/audio/sysvad obj/sysvad
    if ($LASTEXITCODE) { throw "Cannot prepare SysVAD" }
    cl.exe /nologo /W4 /WX /EHsc /O2 /Foobj/queue-test.o /Feobj/queue-test.exe PcmQueueTests.cpp
    if ($LASTEXITCODE) { throw "Queue test compilation failed" }
    & ./obj/queue-test.exe
    if ($LASTEXITCODE) { throw "Queue tests failed" }
    & ./compile.cmd
    if ($LASTEXITCODE) { throw "Driver build failed" }
}
finally {
    Pop-Location
}
