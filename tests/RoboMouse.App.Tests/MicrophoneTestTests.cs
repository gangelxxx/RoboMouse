using RoboMouse.App.Services;
using RoboMouse.App.ViewModels;
using RoboMouse.Core.Configuration;
using RoboMouse.Core.Network.Protocol;
using Xunit;

namespace RoboMouse.App.Tests;

public class MicrophoneTestTests
{
    private static (GeneralPageViewModel Page, MicrophoneSettings Route, IncomingAudioTest Test) Receiver()
    {
        var peer = new PeerConfig { IdentityKey = "paired" };
        var route = new MicrophoneSettings(peer.Id, peer.IdentityKey, true, "") { UseVbCable = true };
        var settings = new AppSettings { Peers = [peer], Microphone = route };
        var test = new IncomingAudioTest();
        return (new GeneralPageViewModel(settings) { IncomingTest = test }, route, test);
    }

    [Theory]
    [InlineData(0, "silent")]
    [InlineData(42, "Incoming signal detected")]
    public async Task IncomingTest_OnlyReportsAudioFromSavedPeer(byte sample, string expected)
    {
        var (page, route, test) = Receiver();
        var recording = page.TestIncomingCommand.ExecuteAsync(null);
        var frame = new byte[MicrophoneAudioMessage.Size];
        Array.Fill(frame, (byte)99);
        test.Observe(route with { IdentityKey = "other" }, frame);
        Array.Fill(frame, sample);
        for (int i = 0; i < MicrophoneTest.ClipBytes / frame.Length; i++)
            test.Observe(route, frame);
        await recording;
        Assert.True(page.HasRecording);
        Assert.Contains(expected, page.TestStatus);
    }

    [Fact]
    public async Task ChangingCable_CancelsIncomingTestAndRequiresSave()
    {
        var (page, _, _) = Receiver();
        var recording = page.TestIncomingCommand.ExecuteAsync(null);
        Assert.True(page.Testing);
        page.SelectedCable = "CABLE-A Input";
        await recording;
        Assert.False(page.HasRecording);
        await page.TestIncomingCommand.ExecuteAsync(null);
        Assert.Contains("Save Receive", page.TestStatus);
    }

    [Fact]
    public async Task IncomingTest_WithoutPacketsReportsConnectionProblem()
    {
        var (page, _, _) = Receiver();
        await page.TestIncomingCommand.ExecuteAsync(null);
        Assert.False(page.HasRecording);
        Assert.Contains("No audio packets", page.TestStatus);
    }

    [Theory]
    [InlineData("CABLE Input", "CABLE Output", 1)]
    [InlineData("CABLE In 16ch", "CABLE Output", 2)]
    [InlineData("CABLE-A Input", "CABLE-A Output", 3)]
    public void SelectedCable_ResolvesCorrespondingEndpoints(string cable, string capture, int index)
    {
        string[] outputs = ["Speakers", "CABLE Input (VB-Audio Virtual C",
            "CABLE In 16ch (VB-Audio Virtual", "CABLE-A Input (VB-Audio Cable A"];
        Assert.Equal(index, VbCableOutput.FindDevice(outputs, cable));
        Assert.Equal(capture, VbCableOutput.RecordingEndpoint(cable));
        Assert.Equal(2, MicrophoneTest.FindInput([(0, "Physical mic"), (2, capture + " (VB-Audio Virtual")], capture, true));
    }

    [Fact]
    public void MissingOrInvalidEndpoint_NeverFallsBackToAnotherDevice()
    {
        Assert.Throws<IOException>(() => VbCableOutput.FindDevice(["Speakers", "CABLE Input"], "Speakers"));
        Assert.Throws<IOException>(() => VbCableOutput.FindDevice(["CABLE Input"], "CABLE-B Input"));
        Assert.Throws<IOException>(() => MicrophoneTest.FindInput([(0, "Desk"), (1, "Desk")], "Desk", false));
        Assert.Throws<IOException>(() => MicrophoneTest.FindInput([(0, "Physical mic")], "CABLE Output", true));
        Assert.False(MicrophoneTest.IsMonitor("CABLE In 16ch (VB-Audio Virtual"));
        Assert.True(MicrophoneTest.IsMonitor("Headphones"));
    }

    [Fact]
    public void Level_HandlesNegativeFullScaleAndSilence()
    {
        Assert.Equal(32768, MicrophoneTest.Peak([0, 128, 255, 127]));
        Assert.Equal(0, MicrophoneTest.Peak(new byte[960]));
    }

    [Fact]
    public async Task LocalTest_UsesSelectedSourceAndDiscardsClipWhenSourceChanges()
    {
        var settings = new AppSettings();
        string? recorded = null;
        var page = new GeneralPageViewModel(settings)
        {
            SelectedInput = "Desk",
            RecordAudio = (name, receiver, _, _) =>
            {
                recorded = receiver ? null : name;
                return Task.FromResult<byte[]>([0, 64]);
            }
        };
        await page.RecordTestCommand.ExecuteAsync(null);
        Assert.Equal("Desk", recorded);
        Assert.True(page.HasRecording);
        Assert.Null(page.GetMicrophoneSettings());
        page.SelectedInput = "Headset";
        Assert.False(page.HasRecording);
        Assert.Empty(page.TestStatus);
    }

    [Fact]
    public async Task CancelDuringRecording_DiscardsLateResult()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = new GeneralPageViewModel(new AppSettings())
        {
            SelectedInput = "Desk",
            RecordAudio = (_, _, _, _) =>
            {
                started.TrySetResult();
                return finish.Task;
            }
        };
        var recording = page.RecordTestCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        page.ClearTest();
        finish.SetResult([0, 64]);
        await recording;
        Assert.False(page.Testing);
        Assert.False(page.HasRecording);
        Assert.Empty(page.TestStatus);
    }

    [Fact]
    public async Task SavingWithSharingOff_RemembersMicrophoneWithoutStartingRelay()
    {
        var settings = Samples.Settings();
        var vm = new SettingsViewModel(settings, new FakeBackend(), new FakeDialogs(), "1.3.5");
        vm.General.SelectedInput = "Desk";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Desk", new GeneralPageViewModel(settings).SelectedInput);
        Assert.Null(settings.Microphone);
    }

    [Fact]
    public void Receiver_ReopensSavedCableAndLabelsItsRecordingDevice()
    {
        var peer = new PeerConfig { IdentityKey = "paired" };
        var settings = new AppSettings { Peers = [peer] };
        var page = new GeneralPageViewModel(settings);
        page.SelectedRoute = page.Routes.Single(r => r.Receive);
        page.SelectedCable = "CABLE-B Input";
        settings.Microphone = page.GetMicrophoneSettings();
        var restored = new GeneralPageViewModel(settings);
        Assert.Equal("CABLE-B Input", restored.SelectedCable);
        Assert.Equal("CABLE-B Output", restored.TestSource);
        Assert.Contains("CABLE-B Output", restored.CableDescription);
    }
}
