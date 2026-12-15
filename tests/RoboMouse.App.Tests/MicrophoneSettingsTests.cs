using RoboMouse.App.Services;
using RoboMouse.App.ViewModels;
using RoboMouse.Core.Configuration;
using Xunit;

namespace RoboMouse.App.Tests;

public class MicrophoneSettingsTests
{
    [Fact]
    public void Capture_WithSplitBuffers_DeliversIntactIndependentPackets()
    {
        var frames = new List<byte[]>();
        var packetizer = new MicrophonePacketizer(frames.Add);
        var bytes = Enumerable.Range(0, 1921).Select(i => (byte)i).ToArray();
        packetizer.Write(bytes.AsSpan(0, 87));
        Assert.Empty(frames);
        packetizer.Write(bytes.AsSpan(87));
        Assert.Equal(2, frames.Count);
        Assert.Equal(bytes[..1920], frames.SelectMany(f => f));
    }

    [Fact]
    public void OnlyPairedPeersHaveRoutes_AndNewIdentityRevokesConsent()
    {
        var peer = new PeerConfig { Name = "Paired", IdentityKey = "old" };
        var settings = new AppSettings { Peers = [peer, new PeerConfig()] };
        var page = new GeneralPageViewModel(settings);
        Assert.Null(page.GetMicrophoneSettings());
        Assert.Equal(3, page.Routes.Count);
        page.SelectedRoute = page.Routes.Single(r => r.Receive);
        settings.Microphone = page.GetMicrophoneSettings();
        Assert.True(new GeneralPageViewModel(settings).IsReceiving);
        peer.IdentityKey = "new";
        Assert.Null(new GeneralPageViewModel(settings).GetMicrophoneSettings());
        Assert.False(settings.Microphone!.Matches(peer.Id, "new"));
        Assert.False(settings.Microphone.Matches("other", "old"));
    }

    [Fact]
    public async Task Save_PersistsInputAndDirection_AndOffClearsBoth()
    {
        var settings = Samples.Settings();
        var peer = new PeerConfig { Name = "Audio", IdentityKey = "key" };
        settings.Peers.Add(peer);
        var vm = new SettingsViewModel(settings, new FakeBackend(), new FakeDialogs(), "1.0.0");
        vm.General.SelectedRoute = vm.General.Routes.Single(r => !r.Receive && r.Id == peer.Id);
        vm.General.SelectedInput = "Desk mic";
        Assert.Null(settings.Microphone);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(new MicrophoneSettings(peer.Id, peer.IdentityKey, false, "Desk mic"), settings.Microphone);
        var page = new GeneralPageViewModel(settings);
        Assert.True(page.IsSending);
        Assert.Equal("Desk mic", page.SelectedInput);
        page.SelectedRoute = page.Routes[0];
        Assert.Null(page.GetMicrophoneSettings());
    }
}
