namespace RoboMouse.Core.Network.Protocol;

// Optional v6 extension. Older peers skip unknown frames and never signal readiness.
public sealed class MicrophoneReadyMessage : Message
{
    public override MessageType Type => MessageType.MicrophoneReady;
    protected override byte[] SerializePayload() => [];
}

public sealed class MicrophoneAudioMessage(byte[] samples) : Message
{
    public const int Size = 960;
    public byte[] Samples { get; } = samples.Length == Size ? samples : throw new ArgumentException(nameof(samples));
    public override MessageType Type => MessageType.MicrophoneAudio;
    protected override byte[] SerializePayload() => Samples;
}
