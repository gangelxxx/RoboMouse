using RoboMouse.Core.Configuration;

namespace RoboMouse.App.Services;

/// <summary>Copies a short clip from the receiver's single audio worker only while a test is active.</summary>
internal sealed class IncomingAudioTest
{
    private Action<MicrophoneSettings, byte[]>? _capture;

    public void Observe(MicrophoneSettings route, byte[] samples) =>
        Volatile.Read(ref _capture)?.Invoke(route, samples);

    public async Task<byte[]> RecordAsync(MicrophoneSettings selected, IProgress<int> level, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var clip = new byte[MicrophoneTest.ClipBytes];
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int used = 0;
        int peak = 0;
        int bytesPerUpdate = clip.Length / (20 * MicrophoneTest.Seconds);
        int nextUpdate = bytesPerUpdate;
        void Capture(MicrophoneSettings route, byte[] samples)
        {
            if (route != selected || !route.Receive || token.IsCancellationRequested || used == clip.Length)
                return;

            int count = Math.Min(samples.Length, clip.Length - used);
            samples.AsSpan(0, count).CopyTo(clip.AsSpan(used));
            used += count;
            peak = Math.Max(peak, MicrophoneTest.Peak(samples));
            if (used >= nextUpdate)
            {
                level.Report(peak);
                peak = 0;
                nextUpdate += bytesPerUpdate;
            }
            if (used == clip.Length)
                finished.TrySetResult();
        }

        if (Interlocked.CompareExchange(ref _capture, Capture, null) != null)
            throw new InvalidOperationException("Another incoming audio test is running.");
        try
        {
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(MicrophoneTest.Seconds + 3), token);
            return clip;
        }
        catch (TimeoutException)
        {
            throw new IOException(Volatile.Read(ref used) == 0
                ? "No audio packets received. Check the connection and Send setting on the other PC."
                : "Incoming audio was interrupted. Check the connection and try again.");
        }
        finally
        {
            Interlocked.Exchange(ref _capture, null);
        }
    }
}
