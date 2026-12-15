using System.Runtime.InteropServices;
using NAudio;
using NAudio.Wave;
using RoboMouse.Core.Network.Protocol;

namespace RoboMouse.App.Services;

/// <summary>Plays incoming speech only to the standard VB-CABLE playback endpoint.</summary>
internal sealed class VbCableOutput : IDisposable
{
    private readonly WaveOutEvent _player;
    private readonly BufferedWaveProvider _buffer = CreateBuffer();

    public VbCableOutput()
    {
        int index = FindDevice(Devices());
        _player = new WaveOutEvent { DeviceNumber = index, DesiredLatency = 40, NumberOfBuffers = 4 };
        try
        {
            _player.Init(_buffer);
            // A USB hotplug between enumeration and Init can renumber WinMM devices.
            // Refuse to start if the selected index no longer belongs to VB-CABLE.
            if (FindDevice(Devices()) != index)
                throw new IOException("Audio devices changed. Retrying VB-CABLE.");
            _player.Play();
        }
        catch
        {
            _player.Dispose();
            throw;
        }
    }

    private static IEnumerable<string> Devices()
    {
        int count = WaveInterop.waveOutGetNumDevs();
        for (int i = 0; i < count; i++)
        {
            // Keep holes in the list so that a failed query never shifts a device index.
            var result = WaveInterop.waveOutGetDevCaps(i, out var caps, Marshal.SizeOf<WaveOutCapabilities>());
            yield return result == MmResult.NoError ? caps.ProductName : string.Empty;
        }
    }

    internal static int FindDevice(IEnumerable<string> devices)
    {
        int match = -1;
        int index = 0;
        foreach (string name in devices)
        {
            // WinMM truncates long names to 31 characters. Exclude CABLE In 16 Ch and A/B.
            if (name.Equals("CABLE Input", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("CABLE Input (VB-Audio", StringComparison.OrdinalIgnoreCase))
            {
                if (match >= 0)
                    throw new IOException("Multiple CABLE Input devices found. Enable only one VB-CABLE.");
                match = index;
            }
            index++;
        }
        return match >= 0 ? match : throw new IOException(
            "CABLE Input is missing. Install VB-CABLE on this PC, restart Windows and enable CABLE Input.");
    }

    internal static BufferedWaveProvider CreateBuffer() => new(new WaveFormat(48000, 16, 1))
    {
        BufferLength = 6 * MicrophoneAudioMessage.Size,
        ReadFully = true
    };

    internal static void Append(BufferedWaveProvider buffer, byte[] samples)
    {
        // Recover from a stalled player without replaying old speech.
        if (buffer.BufferedBytes + samples.Length > buffer.BufferLength)
            buffer.ClearBuffer();
        buffer.AddSamples(samples, 0, samples.Length);
    }

    public void CheckPlayback()
    {
        if (_player.PlaybackState != PlaybackState.Playing ||
            FindDevice(Devices()) != _player.DeviceNumber)
            throw new IOException("VB-CABLE playback stopped. Check CABLE Input.");
    }

    public void Write(byte[] samples) => Append(_buffer, samples);

    public void Dispose() => _player.Dispose();
}
