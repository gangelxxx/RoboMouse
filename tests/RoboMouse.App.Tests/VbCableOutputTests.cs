using RoboMouse.App.Services;
using RoboMouse.App.ViewModels;
using RoboMouse.Core.Configuration;
using RoboMouse.Core.Network.Protocol;
using Xunit;

namespace RoboMouse.App.Tests;

public class VbCableOutputTests
{
    [Fact]
    public async Task CableCapture_ReusesWinMmBuffersForFullClip()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() &&
            Environment.GetEnvironmentVariable("ROBOMOUSE_TEST_VBCABLE") == "1",
            "Requires an idle VB-CABLE and explicit opt-in.");

        using var cable = new VbCableOutput();
        var clip = await MicrophoneTest.RecordAsync("CABLE Output", true, new Progress<int>(), TestContext.Current.CancellationToken);
        cable.CheckPlayback();
        Assert.Equal(48000 * sizeof(short) * MicrophoneTest.Seconds, clip.Length);
    }

    [Fact]
    public void DeviceSelection_PreservesIndexesAndRecognizesWinMmTruncation()
    {
        string[] devices = ["Speakers", "", "CABLE In 16 Ch (VB-Audio Virtual", "CABLE Input (VB-Audio Virtual C"];
        Assert.Equal(3, VbCableOutput.FindDevice(devices));
        Assert.Equal(0, VbCableOutput.FindDevice(["CABLE Input"]));
    }

    [Fact]
    public void MissingOrAmbiguousCable_NeverUsesDefaultPlayback()
    {
        Assert.Throws<IOException>(() => VbCableOutput.FindDevice(
            ["Speakers", "CABLE Output", "CABLE-A Input", "CABLE Input (Realtek)"]));
        Assert.Throws<IOException>(() => VbCableOutput.FindDevice(["CABLE Input", "CABLE Input"]));
    }

    [Fact]
    public void Playback_BurstsOfSixPacketsStayContinuousAfterPreRoll()
    {
        var buffer = new CablePlaybackBuffer();
        Assert.Equal(48000, buffer.WaveFormat.SampleRate);
        Assert.Equal(16, buffer.WaveFormat.BitsPerSample);
        Assert.Equal(1, buffer.WaveFormat.Channels);
        var output = new byte[MicrophoneAudioMessage.Size];
        for (int tick = 0; tick < 120; tick++)
        {
            if (tick % 6 == 0)
                for (int i = 1; i <= 6; i++)
                    buffer.Write(Packet(tick + i));
            Assert.Equal(output.Length, buffer.Read(output));
            Assert.Equal(Packet(Math.Max(0, tick - 5)), output);
        }
    }

    [Fact]
    public void Playback_OverflowDropsOnlyOldestPacketAndPreservesPartialReads()
    {
        var buffer = new CablePlaybackBuffer();
        for (int i = 1; i <= CablePlaybackBuffer.Capacity + 1; i++)
            buffer.Write(Packet(i));
        var output = new byte[2 * MicrophoneAudioMessage.Size];
        buffer.Read(output.AsSpan(0, 128));
        buffer.Read(output.AsSpan(128));
        Assert.Equal(Packet(2), output[..MicrophoneAudioMessage.Size]);
        Assert.Equal(Packet(3), output[MicrophoneAudioMessage.Size..]);
    }

    [Fact]
    public void Playback_ShortBurstDrainsAndRebuffersAfterUnderflow()
    {
        var buffer = new CablePlaybackBuffer();
        var output = Packet(99);
        for (int burst = 1; burst <= 2; burst++)
        {
            buffer.Write(Packet(burst));
            for (int i = 0; i < CablePlaybackBuffer.PreRoll; i++)
            {
                buffer.Read(output);
                Assert.Equal(Packet(0), output);
            }
            buffer.Read(output);
            Assert.Equal(Packet(burst), output);
            buffer.Read(output);
            Assert.Equal(Packet(0), output);
        }
    }

    private static byte[] Packet(int value) =>
        Enumerable.Repeat((byte)value, MicrophoneAudioMessage.Size).ToArray();

    [Fact]
    public void SavedCableChoice_SurvivesSettingsReload()
    {
        var folder = Directory.CreateTempSubdirectory();
        var file = Path.Combine(folder.FullName, "settings.json");
        try
        {
            var peer = new PeerConfig { IdentityKey = "paired" };
            var settings = new AppSettings { Peers = [peer], PairingCode = "K7QM-4XDP-9RLA" };
            var page = new GeneralPageViewModel(settings);
            page.SelectedRoute = page.Routes.Single(r => r.Receive);
            settings.Microphone = page.GetMicrophoneSettings();
            settings.Save(file);
            var restored = AppSettings.Load(file);
            Assert.True(restored.Microphone!.UseVbCable);
            Assert.True(new GeneralPageViewModel(restored).IsReceiving);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void NewReceiverUsesCable_LegacyReceiverKeepsDriverUntilChanged()
    {
        var peer = new PeerConfig { IdentityKey = "paired" };
        var settings = new AppSettings { Peers = [peer] };
        var page = new GeneralPageViewModel(settings);
        page.SelectedRoute = page.Routes.Single(r => r.Receive);
        Assert.True(page.GetMicrophoneSettings()!.UseVbCable);

        settings.Microphone = new MicrophoneSettings(peer.Id, peer.IdentityKey, true, "");
        var legacy = new GeneralPageViewModel(settings);
        Assert.False(legacy.UseVbCable);
        legacy.UseVbCable = true;
        settings.Microphone = legacy.GetMicrophoneSettings();
        Assert.True(new GeneralPageViewModel(settings).UseVbCable);
    }
}
