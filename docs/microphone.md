# Local microphone prototype

This is an experimental capture-only WaveRT driver for Windows 11 x64 (build 22621
or later) and a standalone .NET 10 writer. The desktop app, network protocol and
release installers do not include it. No audio leaves the PC. Any interactive
user with access to the KS filter can supply audio. Use one writer and a single
test user in an isolated VM. Do not use this prototype for trusted calls.

## Build

Use an x64 VS 2022 Developer PowerShell with C++ tools, Windows SDK 10.0.26100.0,
Git, Python 3.9+, PowerShell 7 and .NET 10. From the repository root run

~~~powershell
pwsh -File src/RoboMouse.Audio.Driver/Build.ps1
dotnet build tools/RoboMouse.MicProbe -c Release
~~~

The script downloads a pinned [SysVAD](https://github.com/microsoft/Windows-driver-samples/tree/bc620750290b6bd463a8168ade5e54255ab9cac7/audio/sysvad)
checkout and a checksum-verified WDK NuGet package into obj. It runs the native
queue tests, compiles the driver and runs InfVerif and Inf2Cat. The unsigned SYS,
INF and CAT are in src/RoboMouse.Audio.Driver/bin. The build never installs a
device or changes the machine's trust settings. Keep SysVad-LICENSE.txt with the
sample and its derivatives.

## Test on a disposable Windows VM

Take a snapshot. Use a VM configured for [Microsoft's driver test signing workflow](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/test-signing-driver-packages).
Use a test certificate trusted by that VM. Sign the SYS first, regenerate the
catalog, then sign the CAT. In the driver folder with the SDK tools on PATH and
the test certificate thumbprint in the TestThumbprint environment variable, run
each command separately and verify success before continuing.

~~~powershell
signtool sign /fd SHA256 /sha1 $env:TestThumbprint bin/RoboMouseMic.sys
./obj/c/bin/10.0.26100.0/x86/Inf2Cat.exe /driver:bin /os:10_NI_X64
signtool sign /fd SHA256 /sha1 $env:TestThumbprint bin/RoboMouseMic.cat
~~~

Copy the signed package and the WDK x64 DevCon tool to the VM. From an elevated
shell in the package directory run the following once to create the root device.

~~~powershell
./devcon.exe install RoboMouseMic.inf 'Root\RoboMouseMic'
~~~

In the VM select RoboMouse Microphone in a recording app in shared mode. Start
recording first. From the built MicProbe output folder in a regular console run

~~~powershell
./RoboMouse.MicProbe.exe tone
./RoboMouse.MicProbe.exe list
~~~

Expect ten seconds of 500 Hz followed by silence. For a live test pass through
a physical microphone to the VM and use its listed index, for example
`./RoboMouse.MicProbe.exe mic 0`. Press Enter to stop. Verify silence after
stopping and after restarting the recorder without a writer. Revert the snapshot
when finished.

## Data path

The writer opens the WaveRoboMouse audio interface. KS property set
`41b64aba-a071-4be5-91c1-89831f60e034`, ID 1, accepts 960-byte SET requests
(10 ms at 48 kHz, mono signed PCM16 little endian). A per-miniport FIFO holds
up to 60 ms. Overflow discards the oldest 10 ms and underflow inserts silence.
Entering RUN clears queued audio. The one capture pin is shared by Windows
audio engine clients. There is no clock drift correction or writer arbitration.
