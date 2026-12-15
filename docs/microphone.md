# Microphone sharing (experimental)

## Receive through VB-CABLE

1. Install RoboMouse on both PCs. On the receiving PC only, select **Run VB-Audio
   VB-CABLE setup** if VB-CABLE is not installed. In the second installer choose
   **Install Driver** and restart Windows. If already installed, skip this step.
   VB-CABLE is independent of RoboMouse and stays installed when you remove RoboMouse.
2. Pair the PCs and reopen **Settings > General**. On the receiving PC select
   **Receive from** the sending PC, turn on **Use VB-CABLE**, choose a cable input and save. This is
   the default for new receivers. Existing receiver settings keep their old driver.
3. On the sender choose **Send to** the receiver, select a physical microphone
   and save. Check the tray tooltip or General page for status.
4. In the receiving app, select the microphone shown under **Send received audio to**.
   Both **CABLE Input** and **CABLE In 16ch** feed **CABLE Output**. If separately
   installed, CABLE-A through CABLE-D have matching lettered outputs.
   Keep your speakers or headset selected for playback. Use **Refresh devices**
   after plugging in hardware. Select **Off** and save to stop sharing.

**Received volume** adjusts the virtual microphone on this PC while you move the
slider. Set 0% to mute its output, 100% for the original level or up to 200% to
boost quiet speech. Loud sounds can clip above 100%. **Reset** returns to 100%.
**Save** keeps the level and **Cancel** restores the previous value. Record a new
**Test CABLE Output** clip to check the result. **Test incoming audio** still
captures the original signal, even at 0%. To stop receiving, select **Off** and save.

The receiver buffers up to 70 ms of incoming speech before starting VB-CABLE
playback or recovering from an interruption. This smooths out uneven packet
arrival. The playback queue holds up to 160 ms and drops the oldest packet
when full. The incoming audio test samples the stream before this buffer.

### Test the microphone

In Settings > General, select a source under **Microphone to share** and press
**Record 5 s**. The level moves as you speak. You can test a local microphone
even with sharing off. For a remote test, save both PCs’ sharing settings first,
then reopen General on the receiver. Speak into the sending microphone during
each five-second test under **Received audio test**.

1. **Test incoming audio** records the selected PC’s stream before playback.
   If packets arrive silently, check the sending microphone and mute settings.
2. **Test CABLE Output** records the virtual microphone used by calling apps,
   including other audio routed there. The button follows the selected device.
   If only this test is silent, check the cable selection and Windows levels.

Each test replaces the previous clip without changing live sharing or sending the clip.

Choose headphones or speakers and press **Play**. Use **Stop** to cancel a
recording or playback. **Clear**, switching sources, refreshing devices, leaving
General or closing the window discards the clip. No audio file is written.

[VB-CABLE by VB-Audio](https://www.vb-cable.com/) is donationware. Contributions
are welcome. The standard unmodified package can also be installed separately
from [VB-Audio](https://vb-audio.com/Cable/). Check the
[distribution terms](https://vb-audio.com/Services/licensing.htm) before
deploying in an organization.

To build the offline installer with Inno Setup 6 and .NET 10, run
`pwsh -File packaging/Build-Installer.ps1 -Version 1.3.5 -WithVbCable`
from the repository root. The build checks the SHA-256 of the official
Pack46 archive. To build offline, put VBCABLE_Driver_Pack46.zip in the
output directory first. The installer launches the vendor setup interactively
only when selected. Silent installs skip it.

The saved permission applies to one paired identity. Sharing continues when
the pointer moves and resumes automatically on reconnect. Disabling RoboMouse,
locking the session or losing the receiving peer pauses sharing. The receiver
announces readiness every 500 ms while the virtual device is open. The sender
stops after 1.5 seconds without readiness. Older protocol 6 peers ignore these
optional messages. PCM uses about 0.8 Mbit/s over the existing encrypted
connection. Input takes priority over queued audio. Large transfers and network
stalls can still cause audible dropouts.

## Alternative experimental RoboMouse driver

Turn **Use VB-CABLE** off only to test the custom driver on a Windows 11 x64
VM (build 22621 or later) configured to trust the test signature. Select
**RoboMouse Microphone** in the calling app.

Any interactive user with access to the KS filter can supply audio. Use one
writer and a single test user in an isolated VM. Do not use this prototype for
trusted calls. The standalone MicProbe below sends only local audio.

### Build the experimental driver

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

To bundle the signed package in the full installer, run this from the repository
root in the x64 developer shell with Inno Setup 6 available.

~~~powershell
pwsh -File packaging/Build-Installer.ps1 -Version 1.3.3 -MicrophoneDriver ./src/RoboMouse.Audio.Driver/bin
~~~

The optional task registers a root device and the uninstaller removes that
device. Windows can retain the driver package in the Driver Store. The default
build without the parameter omits the driver.

For manual testing without the installer, copy the signed package and the WDK
x64 DevCon tool to the VM. From an elevated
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
