using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoboMouse.App.Services;
using RoboMouse.Core.Configuration;

namespace RoboMouse.App.ViewModels;

/// <summary>
/// General page: what most people set once. This PC's name, startup, the clipboard, moving between
/// screens and following the controlling PC. Fine-tuning lives on <see cref="AdvancedPageViewModel"/>.
/// </summary>
public sealed partial class GeneralPageViewModel : PageViewModel
{
    [ObservableProperty] private string _machineName;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _startMinimized;
    [ObservableProperty] private string _toggleHotkey;

    public sealed record Route(string Label, string Id, string Key, bool Receive)
    {
        public override string ToString() => Label;
    }

    private readonly IDialogService? _dialogs;
    private readonly MicrophoneSettings? _savedMicrophone;
    [ObservableProperty] private bool _useVbCable;

    [RelayCommand]
    private void OpenVbCable() => _dialogs?.Open("https://vb-audio.com/Cable/");

    public List<Route> Routes { get; } = [new("Off", "", "", false)];
    public bool HasAudioPeers => Routes.Count > 1;
    [ObservableProperty] private List<string> _inputs = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSending), nameof(IsReceiving))]
    private Route? _selectedRoute;
    [ObservableProperty] private string? _selectedInput;
    [ObservableProperty] private string _microphoneStatus = string.Empty;
    public bool IsSending => SelectedRoute is { Receive: false, Key.Length: > 0 };
    public bool IsReceiving => SelectedRoute is { Receive: true };

    internal MicrophoneSettings? GetMicrophoneSettings() =>
        SelectedRoute is { Key.Length: > 0 } route
            ? new(route.Id, route.Key, route.Receive, route.Receive ? "" : SelectedInput ?? "")
            {
                UseVbCable = route.Receive && UseVbCable,
                CableInput = route.Receive && UseVbCable ? SelectedCable ?? VbCableOutput.Standard : VbCableOutput.Standard
            }
            : null;

    [ObservableProperty] private bool _shareClipboard;
    [ObservableProperty] private bool _syncText;
    [ObservableProperty] private bool _syncImages;
    [ObservableProperty] private bool _shareFiles;

    [ObservableProperty] private bool _wrapAround;
    [ObservableProperty] private bool _followHostPower;
    [ObservableProperty] private bool _lockWithHost;
    [ObservableProperty] private bool _screensaverWithHost;

    /// <summary>Under "Start with Windows": says when Windows itself has it turned off.</summary>
    [ObservableProperty] private string? _startupDescription;

    /// <summary>Shows what Windows reports for the startup entry.</summary>
    public void ShowStartupState(StartupState state) => StartupDescription = state switch
    {
        StartupState.DisabledByUser => "Turned off in the Startup apps list (Task Manager or Settings > Apps > Startup). Turn it back on there.",
        StartupState.DisabledByPolicy => "Blocked by a policy on this PC.",
        _ => null
    };

    /// <summary>Writes the clipboard switches into the settings (the size limit is on the Advanced page).</summary>
    internal void SaveClipboard(ClipboardSettings clipboard)
    {
        clipboard.Enabled = ShareClipboard;
        clipboard.SyncText = SyncText;
        clipboard.SyncImages = SyncImages;
        clipboard.SyncFiles = ShareFiles;
    }

    public GeneralPageViewModel(AppSettings settings, IDialogService? dialogs = null)
    {
        _dialogs = dialogs;
        _receiverVolume = settings.ReceiverVolume;
        _previewVolume = settings.PreviewReceiverVolume;
        _useVbCable = settings.Microphone is not { Receive: true, UseVbCable: false };
        foreach (var peer in settings.Peers.Where(p => p != null && !string.IsNullOrWhiteSpace(p.IdentityKey)))
        {
            var name = settings.Peers.Any(other => other != null && other != peer && other.Name == peer.Name)
                ? $"{peer.Name} ({peer.Address})" : peer.Name;
            Routes.Add(new($"Send to {name}", peer.Id, peer.IdentityKey, false));
            Routes.Add(new($"Receive from {name}", peer.Id, peer.IdentityKey, true));
        }
        var saved = settings.Microphone;
        _savedMicrophone = saved;
        _selectedRoute = Routes.FirstOrDefault(r => saved != null &&
            saved.Matches(r.Id, r.Key) && saved.Receive == r.Receive) ?? Routes[0];
        _selectedInput = saved is { Receive: false } ? saved.Input : settings.PreferredMicrophone;
        _selectedCable = saved is { Receive: true, UseVbCable: true } ? saved.CableInput : null;
        RefreshDevices();
        _machineName = settings.MachineName;
        _startWithWindows = settings.StartWithWindows;
        _startMinimized = settings.StartMinimized;
        _toggleHotkey = settings.ToggleHotkey ?? string.Empty;
        _shareClipboard = settings.Clipboard.Enabled;
        _syncText = settings.Clipboard.SyncText;
        _syncImages = settings.Clipboard.SyncImages;
        _shareFiles = settings.Clipboard.SyncFiles;
        _wrapAround = settings.WrapAround;
        _followHostPower = settings.FollowHostPower;
        _lockWithHost = settings.LockWithHost;
        _screensaverWithHost = settings.ScreensaverWithHost;
    }
}
