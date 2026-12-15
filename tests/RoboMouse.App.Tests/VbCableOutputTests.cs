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
    public void Playback_EmitsSilenceOnUnderflowAndDropsStaleSpeechOnOverflow()
    {
        var buffer = VbCableOutput.CreateBuffer();
        Assert.Equal(48000, buffer.WaveFormat.SampleRate);
        Assert.Equal(16, buffer.WaveFormat.BitsPerSample);
        Assert.Equal(1, buffer.WaveFormat.Channels);
        var packet = new byte[MicrophoneAudioMessage.Size];
        Array.Fill(packet, (byte)7);
        for (int i = 0; i < 6; i++)
            VbCableOutput.Append(buffer, packet);
        Array.Fill(packet, (byte)42);
        VbCableOutput.Append(buffer, packet);

        var output = new byte[packet.Length * 2];
        Array.Fill(output, (byte)1);
        Assert.Equal(output.Length, buffer.Read(output));
        Assert.Equal(packet, output[..packet.Length]);
        Assert.Equal(new byte[packet.Length], output[packet.Length..]);
    }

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
