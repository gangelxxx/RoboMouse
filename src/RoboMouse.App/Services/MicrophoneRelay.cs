using NAudio.Wave;
using RoboMouse.Core;
using RoboMouse.Core.Configuration;
using RoboMouse.Core.Network;
using RoboMouse.Core.Network.Protocol;
using RoboMouse.MicProbe;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace RoboMouse.App.Services;

internal sealed class MicrophoneRelay : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private readonly AppSettings _settings;
    private readonly RoboMouseService _service;
    private readonly Action<string> _report;
    private string _status = string.Empty;
    internal IncomingAudioTest IncomingTest { get; } = new();

    public MicrophoneRelay(AppSettings settings, RoboMouseService service, Action<string> report)
    {
        _settings = settings;
        _service = service;
        _report = report;
        _worker = Task.Run(() => RunAsync(_stop.Token));
    }

    internal static IEnumerable<(int Index, string Name)> Inputs(bool includeVirtual = false)
    {
        if (!OperatingSystem.IsWindows())
            yield break;

        for (int i = 0; i < WaveIn.DeviceCount; i++)
        {
            var name = WaveIn.GetCapabilities(i).ProductName;
            if (includeVirtual || (!name.Contains("RoboMouse", StringComparison.OrdinalIgnoreCase) &&
                !name.StartsWith("CABLE", StringComparison.OrdinalIgnoreCase)))
                yield return (i, name);
        }
    }

    private void Report(string text)
    {
        if (_status == text)
            return;
        _status = text;
        _report(text);
    }

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var route = _settings.Microphone;
                if (route == null || !_service.CanShareMicrophone)
                    Report(route == null ? "" : "Paused");
                else if (!string.IsNullOrEmpty(route.PeerId) && _service.GetConnection(route.PeerId) is { IsConnected: true } peer &&
                    route.Matches(peer.PeerId, Convert.ToBase64String(peer.PeerIdentityKey)))
                {
                    bool Active() => !token.IsCancellationRequested && _service.CanShareMicrophone &&
                        _settings.Microphone == route && peer.IsConnected && _service.GetConnection(route.PeerId) == peer;

                    if (route.Receive)
                        await ReceiveAsync(peer, route, Active);
                    else
                        await SendAsync(peer, route.Input, Active);
                }
                else
                    Report("Waiting for the paired PC");
            }
            catch (Exception e)
            {
                Report($"Unavailable. {e.Message}");
                await Task.Delay(1500, token);
            }
            await Task.Delay(200, token);
        }
    }

    internal static byte[] ApplyVolume(byte[] samples, int percent)
    {
        if (percent == 100)
            return samples;

        var output = new byte[samples.Length];
        if (percent == 0)
            return output;

        var source = MemoryMarshal.Cast<byte, short>(samples);
        var target = MemoryMarshal.Cast<byte, short>(output.AsSpan());
        for (int i = 0; i < source.Length; i++)
            target[i] = (short)Math.Clamp(source[i] * percent / 100, short.MinValue, short.MaxValue);
        return output;
    }

    private async Task ReceiveAsync(PeerConnection peer, MicrophoneSettings route, Func<bool> active)
    {
        using var cable = route.UseVbCable ? new VbCableOutput(route.CableInput) : null;
        using var device = route.UseVbCable ? null : Microphone.Open();
        var audio = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(cable != null ? CablePlaybackBuffer.Capacity : 6)
        {
            FullMode = BoundedChannelFullMode.DropOldest
        });
        void OnMessage(object? sender, Message message)
        {
            if (message is MicrophoneAudioMessage frame)
                audio.Writer.TryWrite(frame.Samples);
        }

        peer.MessageReceived += OnMessage;
        try
        {
            long nextReady = 0;
            long lastAudio = -2000;
            while (active())
            {
                var now = Environment.TickCount64;
                if (now >= nextReady)
                {
                    cable?.CheckPlayback();
                    peer.Post(new MicrophoneReadyMessage());
                    nextReady = now + 500;
                }
                if (audio.Reader.TryRead(out var samples))
                {
                    IncomingTest.Observe(route, samples);
                    var output = ApplyVolume(samples, _settings.ActiveReceiverVolume);
                    if (cable != null)
                        cable.Write(output);
                    else
                        Microphone.Send(device!, output);
                    lastAudio = now;
                }
                else
                    await Task.Delay(5);

                Report(now - lastAudio < 1500 ? $"Receiving from {peer.PeerName}" : $"Waiting for audio from {peer.PeerName}");
            }
        }
        finally
        {
            peer.MessageReceived -= OnMessage;
        }
    }

    private async Task SendAsync(PeerConnection peer, string name, Func<bool> active)
    {
        long expires = 0;
        void OnMessage(object? sender, Message message)
        {
            if (message is MicrophoneReadyMessage)
                Interlocked.Exchange(ref expires, Environment.TickCount64 + 1500);
        }

        peer.MessageReceived += OnMessage;
        try
        {
            Report($"Waiting for {peer.PeerName} to enable receiving");
            while (active() && Environment.TickCount64 >= Interlocked.Read(ref expires))
                await Task.Delay(100);
            if (!active())
                return;

            var matches = Inputs().Where(d => d.Name == name).ToArray();
            if (matches.Length != 1)
                throw new IOException("Select a unique physical input in General.");
            using var input = new WaveIn
            {
                DeviceNumber = matches[0].Index,
                WaveFormat = new WaveFormat(48000, 16, 1),
                BufferMilliseconds = 10
            };
            bool Ready() => active() && Environment.TickCount64 < Interlocked.Read(ref expires);
            var stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
            input.RecordingStopped += (_, e) => stopped.TrySetResult(e.Exception);
            var packets = new MicrophonePacketizer(data =>
            {
                if (Ready())
                    peer.Post(new MicrophoneAudioMessage(data));
            });
            input.DataAvailable += (_, e) => packets.Write(e.Buffer.AsSpan(0, e.BytesRecorded));
            if (!Ready())
                return;
            input.StartRecording();
            Report($"Sending to {peer.PeerName}");
            while (Ready() && !stopped.Task.IsCompleted)
                await Task.Delay(50);
            input.StopRecording();
            if (await stopped.Task is { } error)
                throw error;
        }
        finally
        {
            peer.MessageReceived -= OnMessage;
        }
    }

    public void Dispose()
    {
        if (_stop.IsCancellationRequested)
            return;
        _stop.Cancel();
        _ = _worker.ContinueWith(_ => _stop.Dispose(), TaskScheduler.Default);
    }
}
