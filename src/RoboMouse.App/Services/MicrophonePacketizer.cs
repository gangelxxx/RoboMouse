using RoboMouse.Core.Network.Protocol;

namespace RoboMouse.App.Services;

internal sealed class MicrophonePacketizer(Action<byte[]> emit)
{
    private byte[] _packet = new byte[MicrophoneAudioMessage.Size];
    private int _used;

    public void Write(ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            int take = Math.Min(_packet.Length - _used, data.Length);
            data[..take].CopyTo(_packet.AsSpan(_used));
            _used += take;
            data = data[take..];
            if (_used == _packet.Length)
            {
                emit(_packet);
                _packet = new byte[MicrophoneAudioMessage.Size];
                _used = 0;
            }
        }
    }
}
