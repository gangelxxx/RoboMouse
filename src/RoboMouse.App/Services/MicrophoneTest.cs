using System.Runtime.InteropServices;
using NAudio.Wave;

namespace RoboMouse.App.Services;

internal static class MicrophoneTest
{
    public const int Seconds = 5;
    private static WaveFormat Format => new(48000, 16, 1);
    internal static int ClipBytes => Seconds * Format.AverageBytesPerSecond;

    internal static int Peak(ReadOnlySpan<byte> pcm)
    {
        int peak = 0;
        foreach (short sample in MemoryMarshal.Cast<byte, short>(pcm))
            peak = Math.Max(peak, Math.Abs((int)sample));
        return peak;
    }

    internal static bool IsMonitor(string device) =>
        !string.IsNullOrWhiteSpace(device) &&
        !device.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) &&
        !device.Contains("CABLE", StringComparison.OrdinalIgnoreCase) &&
        !device.Contains("RoboMouse", StringComparison.OrdinalIgnoreCase);

    internal static int FindInput(IEnumerable<(int Index, string Name)> devices, string name, bool receiver)
    {
        var matches = devices.Where(d => d.Name == name || (receiver &&
            (name == "RoboMouse" ? d.Name.Contains("RoboMouse", StringComparison.OrdinalIgnoreCase)
                : d.Name.StartsWith(name + " (VB-Audio", StringComparison.OrdinalIgnoreCase)))).ToArray();
        return matches.Length == 1 ? matches[0].Index :
            throw new IOException($"Cannot identify {name}. Check Windows recording devices and refresh.");
    }

    public static async Task<byte[]> RecordAsync(string name, bool receiver, IProgress<int> level, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int index = FindInput(MicrophoneRelay.Inputs(receiver), name, receiver);
        using var input = new WaveIn { DeviceNumber = index, WaveFormat = Format, BufferMilliseconds = 50 };
        var clip = new byte[ClipBytes];
        int used = 0;
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        input.DataAvailable += (_, e) =>
        {
            int count = Math.Min(clip.Length - used, e.BytesRecorded);
            if (count == 0 || token.IsCancellationRequested)
                return;
            var data = e.Buffer.AsSpan(0, count);
            data.CopyTo(clip.AsSpan(used));
            used += count;
            level.Report(Peak(data));
            if (used == clip.Length)
                finished.TrySetResult();
        };
        input.RecordingStopped += (_, e) =>
            finished.TrySetException(e.Exception ?? new IOException("Recording stopped early."));
        token.ThrowIfCancellationRequested();
        input.StartRecording();
        try
        {
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(Seconds + 3), token);
            return clip;
        }
        finally
        {
            input.StopRecording();
        }
    }

    public static async Task PlayAsync(byte[] clip, string device, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int FindMonitor()
        {
            var indexes = VbCableOutput.Devices().Select((name, index) => (name, index))
                .Where(d => d.name == device && IsMonitor(d.name)).ToArray();
            return indexes.Length == 1 ? indexes[0].index :
                throw new IOException("Select a unique headset or speaker and refresh the devices.");
        }

        using var stream = new RawSourceWaveStream(new MemoryStream(clip, false), Format);
        using var player = new WaveOut { DeviceNumber = FindMonitor(), BufferMilliseconds = 50, NumberOfBuffers = 2 };
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.PlaybackStopped += (_, e) =>
        {
            if (e.Exception != null)
                finished.TrySetException(e.Exception);
            else
                finished.TrySetResult();
        };
        player.Init(stream);
        if (player.DeviceNumber != FindMonitor())
            throw new IOException("The playback device changed. Refresh and try again.");
        token.ThrowIfCancellationRequested();
        player.Play();
        try
        {
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(Seconds + 3), token);
        }
        finally
        {
            player.Stop();
        }
    }
}
