namespace RoboMouse.Core.Configuration;

/// <summary>Permission for one direction and one pinned peer. Null disables audio.</summary>
public sealed record MicrophoneSettings(string PeerId, string IdentityKey, bool Receive, string Input)
{
    // Existing receiver permissions stay tied to the original RoboMouse driver.
    public bool UseVbCable { get; init; }

    public string CableInput { get; init; } = "CABLE Input";

    public bool Matches(string id, string key) =>
        !string.IsNullOrWhiteSpace(key) && PeerId == id && IdentityKey == key;
}
