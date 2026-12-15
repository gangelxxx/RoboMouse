using NAudio.Wave;
using RoboMouse.Core.Network.Protocol;

namespace RoboMouse.App.Services;

/// <summary>Absorbs bursts of 10 ms microphone packets before WinMM plays them.</summary>
internal sealed class CablePlaybackBuffer : IWaveProvider
{
    internal const int Capacity = 16;
    internal const int PreRoll = 7;
    private const int PacketBytes = MicrophoneAudioMessage.Size;
    private readonly Queue<byte[]> _packets = new(Capacity);
    private int _offset;
    private int _waitBytes;
    private bool _playing;

    public WaveFormat WaveFormat { get; } = new(48000, 16, 1);

    // The relay hands off immutable message payloads.
    public void Write(byte[] samples)
    {
        if (samples.Length != PacketBytes)
            throw new ArgumentException("Expected a 10 ms microphone packet.", nameof(samples));
        lock (_packets)
        {
            if (_packets.Count == Capacity)
            {
                _packets.Dequeue();
                _offset = 0;
            }
            _packets.Enqueue(samples);
        }
    }

    public int Read(Span<byte> buffer)
    {
        int length = buffer.Length;
        lock (_packets)
        {
            // Bound the wait even if a short burst is followed by a disconnect.
            if (!_playing && _packets.Count > 0)
            {
                _playing = _packets.Count >= PreRoll || _waitBytes >= PreRoll * PacketBytes;
                if (!_playing)
                    _waitBytes += length;
            }
            while (_playing && !buffer.IsEmpty)
            {
                if (!_packets.TryPeek(out var packet))
                {
                    _playing = false;
                    _waitBytes = 0;
                    break;
                }
                int take = Math.Min(PacketBytes - _offset, buffer.Length);
                packet.AsSpan(_offset, take).CopyTo(buffer);
                buffer = buffer[take..];
                _offset += take;
                if (_offset == PacketBytes)
                {
                    _packets.Dequeue();
                    _offset = 0;
                }
            }
        }
        buffer.Clear();
        return length;
    }
}
