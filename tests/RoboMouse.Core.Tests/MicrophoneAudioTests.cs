using System.Net;
using System.Net.Sockets;
using RoboMouse.Core.Network;
using RoboMouse.Core.Network.Protocol;
using Xunit;

namespace RoboMouse.Core.Tests;

public class MicrophoneAudioTests
{
    [Fact]
    public async Task EncryptedPeers_ExchangeReadinessAndAudio()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var code = SecureChannel.DerivePairingKey("K7QM-4XDP-9RLA");
        using var a = IdentityKey.Create();
        using var b = IdentityKey.Create();
        var connect = PeerConnection.ConnectAsync("127.0.0.1", port, new ChannelCredentials(code, a),
            "a", "Sender", 1, 1, 0, ct);
        using var tcp = await listener.AcceptTcpClientAsync(ct);
        using var receiver = await PeerConnection.AcceptAsync(tcp, new ChannelCredentials(code, b),
            "b", "Receiver", 1, 1, port, ct);
        using var sender = await connect;
        var received = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var data = new byte[MicrophoneAudioMessage.Size];
        data[42] = 123;
        sender.MessageReceived += (_, message) =>
        {
            if (message is MicrophoneReadyMessage)
                sender.Post(new MicrophoneAudioMessage(data));
        };
        receiver.MessageReceived += (_, message) =>
        {
            if (message is MicrophoneAudioMessage audio)
                received.TrySetResult(audio.Samples);
        };
        sender.Start();
        receiver.Start();
        receiver.Post(new MicrophoneReadyMessage());
        Assert.Equal(data, await received.Task.WaitAsync(ct));
    }

    [Fact]
    public void ReadyAndPcm_RoundTripWithoutAcceptingWrongLengths()
    {
        Assert.IsType<MicrophoneReadyMessage>(Message.Deserialize(new MicrophoneReadyMessage().Serialize()));
        var packet = new byte[MicrophoneAudioMessage.Size];
        packet[^1] = 73;
        var wire = new MicrophoneAudioMessage(packet).Serialize();
        Assert.Equal(packet, Assert.IsType<MicrophoneAudioMessage>(Message.Deserialize(wire)).Samples);

        wire[3] = (byte)MessageType.MicrophoneReady;
        Assert.Null(Message.Deserialize(wire));
        var empty = new MicrophoneReadyMessage().Serialize();
        empty[3] = (byte)MessageType.MicrophoneAudio;
        Assert.Null(Message.Deserialize(empty));
    }

    [Fact]
    public void CongestedLink_PrioritizesInputAndKeepsOnlyLatestAudio()
    {
        var queue = new OutboundQueue();
        for (byte i = 0; i < 10; i++)
        {
            var packet = new byte[MicrophoneAudioMessage.Size];
            packet[0] = i;
            queue.Post(new MicrophoneAudioMessage(packet));
        }
        queue.Post(new MouseMessage());
        Assert.Equal(7, queue.Count);
        var batch = new List<Message>();
        queue.DrainTo(batch);
        Assert.IsType<MouseMessage>(batch[0]);
        Assert.Equal(new byte[] { 4, 5, 6, 7, 8, 9 }, batch.OfType<MicrophoneAudioMessage>().Select(m => m.Samples[0]));
        Assert.Equal(0, queue.Count);
    }
}
