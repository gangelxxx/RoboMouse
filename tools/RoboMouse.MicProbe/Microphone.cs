using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RoboMouse.MicProbe;

internal static unsafe class Microphone
{
    public const int PacketSize = 960;
    private const uint KsProperty = 0x002F0003;
    private static readonly Guid Audio = new("6994AD04-93EF-11D0-A3CC-00A0C9223196");

    [StructLayout(LayoutKind.Sequential)]
    private struct Property
    {
        public Guid Set;
        public uint Id;
        public uint Flags;
    }

    public static SafeFileHandle Open()
    {
        Check(CM_Get_Device_Interface_List_SizeW(out uint size, in Audio, 0, 0));
        var names = new char[size];
        fixed (char* buffer = names)
            Check(CM_Get_Device_Interface_ListW(in Audio, 0, buffer, size, 0));

        string path = new string(names).Split('\0').SingleOrDefault(
            name => name.EndsWith(@"\WaveRoboMouse", StringComparison.OrdinalIgnoreCase))
            ?? throw new IOException("RoboMouse Microphone is missing or disabled.");
        return File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
    }

    public static void Send(SafeFileHandle device, ReadOnlySpan<byte> samples)
    {
        if (samples.Length != PacketSize)
            throw new ArgumentException("Expected 10 ms of PCM16 mono at 48 kHz.", nameof(samples));

        Property property = new()
        {
            Set = new Guid("41b64aba-a071-4be5-91c1-89831f60e034"),
            Id = 1,
            Flags = 2 // KSPROPERTY_TYPE_SET
        };
        // KS takes the value in the second buffer even on SET.
        fixed (byte* value = samples)
        {
            if (!DeviceIoControl(device, KsProperty, &property, sizeof(Property), value, samples.Length, out _, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private static void Check(uint result)
    {
        if (result != 0)
            throw new IOException($"Audio device enumeration failed (CONFIGRET 0x{result:X}).");
    }

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_Device_Interface_List_SizeW(out uint size, in Guid category, nint id, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_Device_Interface_ListW(in Guid category, nint id, char* names, uint size, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, Property* property, int size,
        byte* data, int length, out int written, nint overlapped);
}
