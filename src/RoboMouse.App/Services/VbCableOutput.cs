using NAudio;
using NAudio.Wave;

namespace RoboMouse.App.Services;

/// <summary>Plays incoming speech only to the selected VB-CABLE playback endpoint.</summary>
internal sealed class VbCableOutput : IDisposable
{
    private readonly WaveOut _player;
    private readonly BufferedWaveProvider _buffer = CreateBuffer();

    internal const string Standard = "CABLE Input";
    internal const string Multichannel = "CABLE In 16ch";
    private static readonly string[] Names = [Standard, Multichannel, "CABLE-A Input", "CABLE-B Input", "CABLE-C Input", "CABLE-D Input"];
    private readonly string _name;

    public VbCableOutput(string name = Standard)
    {
        _name = name;
        int index = FindDevice(Devices(), name);
        _player = new WaveOut { DeviceNumber = index, BufferMilliseconds = 10, NumberOfBuffers = 4 };
        try
        {
            _player.Init(_buffer);
            // A USB hotplug between enumeration and Init can renumber WinMM devices.
            // Refuse to start if the selected index no longer belongs to VB-CABLE.
            if (FindDevice(Devices(), name) != index)
                throw new IOException("Audio devices changed. Retrying VB-CABLE.");
            _player.Play();
        }
        catch
        {
            _player.Dispose();
            throw;
        }
    }

    internal static IEnumerable<string> Devices()
    {
        if (!OperatingSystem.IsWindows())
            yield break;
        int count = WaveOut.DeviceCount;
        for (int i = 0; i < count; i++)
        {
            // Keep holes in the list so that a failed query never shifts a device index.
            string name;
            try
            {
                name = WaveOut.GetCapabilities(i).ProductName;
            }
            catch (MmException)
            {
                name = string.Empty;
            }
            yield return name;
        }
    }

    internal static string? CableName(string device) =>
        Names.FirstOrDefault(name => Matches(device, name)) ??
        (Matches(device, "CABLE In 16 Ch") ? Multichannel : null);

    private static bool Matches(string device, string name) =>
        device.Equals(name, StringComparison.OrdinalIgnoreCase) ||
        device.StartsWith(name + " (VB-Audio", StringComparison.OrdinalIgnoreCase);

    internal static string RecordingEndpoint(string cable) => cable == Multichannel || !Names.Contains(cable)
        ? "CABLE Output" : cable.Replace(" Input", " Output", StringComparison.Ordinal);

    internal static int FindDevice(IEnumerable<string> devices, string selected = Standard)
    {
        int match = -1;
        int index = 0;
        foreach (string name in devices)
        {
            // Never treat a missing or corrupt saved choice as the default playback device.
            if (CableName(name) is { } cable && cable == selected)
            {
                if (match >= 0)
                    throw new IOException("Multiple matching VB-CABLE devices found. Enable only one.");
                match = index;
            }
            index++;
        }
        return match >= 0 ? match : throw new IOException(
            $"{selected} is missing. Check the selected VB-CABLE device in General.");
    }

    internal static BufferedWaveProvider CreateBuffer() =>
        new(new WaveFormat(48000, 16, 1), TimeSpan.FromMilliseconds(60)) { ReadFully = true };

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
            FindDevice(Devices(), _name) != _player.DeviceNumber)
            throw new IOException("VB-CABLE playback stopped. Check the selected cable.");
    }

    public void Write(byte[] samples) => Append(_buffer, samples);

    public void Dispose() => _player.Dispose();
}
