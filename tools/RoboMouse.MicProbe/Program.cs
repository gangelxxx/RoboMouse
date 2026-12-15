using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using NAudio.Wave;

namespace RoboMouse.MicProbe;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args is ["list"])
            {
                for (int i = 0; i < WaveInEvent.DeviceCount; i++)
                    Console.WriteLine($"{i}  {WaveInEvent.GetCapabilities(i).ProductName}");
                return 0;
            }

            if (args is ["tone"])
            {
                using var device = Microphone.Open();
                Console.WriteLine("Sending 500 Hz for 10 seconds.");
                short[] samples = new short[Microphone.PacketSize / 2];
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = (short)(4000 * Math.Sin(2 * Math.PI * i / 96));

                var clock = Stopwatch.StartNew();
                for (int i = 0; i < 1000; i++)
                {
                    Microphone.Send(device, MemoryMarshal.AsBytes(samples.AsSpan()));
                    int delay = (int)((i + 1) * 10 - clock.ElapsedMilliseconds);
                    if (delay > 0)
                        Thread.Sleep(delay);
                }
                return 0;
            }

            if (args is ["mic", var number] && int.TryParse(number, out int index)
                && index >= 0 && index < WaveInEvent.DeviceCount)
            {
                using var device = Microphone.Open();
                Relay(device, index);
                return 0;
            }

            Console.Error.WriteLine("Usage: RoboMouse.MicProbe list | tone | mic <input number>");
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void Relay(SafeFileHandle device, int index)
    {
        string name = WaveInEvent.GetCapabilities(index).ProductName;
        if (name.Contains("RoboMouse", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Select a physical microphone.");

        using var input = new WaveInEvent
        {
            DeviceNumber = index,
            WaveFormat = new WaveFormat(48000, 16, 1),
            BufferMilliseconds = 10
        };
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        input.RecordingStopped += (_, e) =>
        {
            if (e.Exception != null)
                stopped.TrySetException(e.Exception);
            else
                stopped.TrySetResult();
        };
        byte[] packet = new byte[Microphone.PacketSize];
        int used = 0;
        input.DataAvailable += (_, e) =>
        {
            var data = e.Buffer.AsSpan(0, e.BytesRecorded);
            while (!data.IsEmpty)
            {
                int take = Math.Min(packet.Length - used, data.Length);
                data[..take].CopyTo(packet.AsSpan(used));
                used += take;
                data = data[take..];
                if (used == packet.Length)
                {
                    Microphone.Send(device, packet);
                    used = 0;
                }
            }
        };
        input.StartRecording();
        Console.WriteLine($"Relaying {name} locally. Press Enter to stop.");
        try
        {
            Task.WhenAny(stopped.Task, Task.Run(Console.ReadLine)).GetAwaiter().GetResult();
        }
        finally
        {
            input.StopRecording();
        }
        stopped.Task.GetAwaiter().GetResult();
    }
}
