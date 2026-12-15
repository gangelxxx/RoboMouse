using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoboMouse.App.Services;
using RoboMouse.Core.Configuration;

namespace RoboMouse.App.ViewModels;

public sealed partial class GeneralPageViewModel
{
    private CancellationTokenSource? _operation;
    private byte[]? _clip;
    private readonly Action<int?> _previewVolume;
    [ObservableProperty] private int _receiverVolume;
    public int MaxReceiverVolume => AppSettings.MaxReceiverVolume;

    private void PreviewVolume() =>
        _previewVolume(IsReceiving && GetMicrophoneSettings() == _savedMicrophone ? ReceiverVolume : null);

    partial void OnReceiverVolumeChanged(int value) => PreviewVolume();

    [RelayCommand]
    private void ResetVolume() => ReceiverVolume = 100;
    internal IncomingAudioTest? IncomingTest { get; init; }
    internal Func<string, bool, IProgress<int>, CancellationToken, Task<byte[]>> RecordAudio { get; init; } =
        MicrophoneTest.RecordAsync;
    [ObservableProperty] private List<string> _cables = [];
    [ObservableProperty] private List<string> _monitors = [];
    [ObservableProperty] private string? _selectedMonitor;
    [ObservableProperty] private string? _selectedCable;
    [ObservableProperty] private string _testStatus = string.Empty;
    [ObservableProperty] private double _level;
    [ObservableProperty] private bool _testing;
    [ObservableProperty] private bool _hasRecording;

    public string CableOutput => VbCableOutput.RecordingEndpoint(SelectedCable ?? VbCableOutput.Standard);
    public string CableDescription => $"In your calling app, select {CableOutput} as the microphone.";
    public string TestSource => IsReceiving
        ? (UseVbCable ? CableOutput : "RoboMouse")
        : SelectedInput ?? "";
    public string TestTitle => IsReceiving ? "Received audio test" : "Microphone test";
    public string RecordLabel => IsReceiving ? $"Test {TestSource}" : "Record 5 s";
    public string TestHint => IsReceiving
        ? $"Speak on the sending PC. Record 5 seconds of incoming audio or check what apps hear on {TestSource}."
        : "Speak into the selected microphone. The test clip stays in memory on this PC.";

    partial void OnSelectedRouteChanged(Route? value) => RouteChanged();
    partial void OnSelectedInputChanged(string? value) => ClearTest();
    partial void OnUseVbCableChanged(bool value) => RouteChanged();
    private void RouteChanged()
    {
        PreviewVolume();
        ClearTest();
    }
    partial void OnSelectedCableChanged(string? value)
    {
        RouteChanged();
        OnPropertyChanged(nameof(CableOutput));
        OnPropertyChanged(nameof(CableDescription));
    }

    [RelayCommand]
    private void RefreshDevices()
    {
        ClearTest();
        var source = SelectedInput;
        var cable = SelectedCable;
        var monitor = SelectedMonitor;
        try
        {
            var inputs = MicrophoneRelay.Inputs().Select(d => d.Name).ToList();
            var outputs = OperatingSystem.IsWindows() ? VbCableOutput.Devices().ToList() : [];
            var cables = outputs.Select(VbCableOutput.CableName).OfType<string>().Distinct().ToList();
            var monitors = outputs.Where(MicrophoneTest.IsMonitor).ToList();
            // Preserve a disconnected device rather than silently switching the user's microphone.
            source ??= inputs.FirstOrDefault();
            cable ??= cables.Contains(VbCableOutput.Standard) ? VbCableOutput.Standard :
                cables.FirstOrDefault() ?? VbCableOutput.Standard;
            if (!string.IsNullOrEmpty(source) && !inputs.Contains(source))
                inputs.Add(source);
            if (!cables.Contains(cable))
                cables.Add(cable);
            Inputs = inputs;
            Cables = cables;
            Monitors = monitors;
            SelectedInput = source;
            SelectedCable = cable;
            SelectedMonitor = monitor != null && monitors.Contains(monitor) ? monitor : monitors.FirstOrDefault();
        }
        catch (Exception e)
        {
            TestStatus = $"Cannot list audio devices. {e.Message}";
        }
    }

    [RelayCommand]
    internal void ClearTest()
    {
        _operation?.Cancel();
        _clip = null;
        HasRecording = false;
        Level = 0;
        TestStatus = "";
        OnPropertyChanged(nameof(TestSource));
        OnPropertyChanged(nameof(TestTitle));
        OnPropertyChanged(nameof(RecordLabel));
        OnPropertyChanged(nameof(TestHint));
    }

    [RelayCommand]
    private void StopTest() => _operation?.Cancel();

    [RelayCommand]
    private Task RecordTestAsync() => RunTestAsync(false);

    [RelayCommand]
    private Task TestIncomingAsync() => RunTestAsync(false, incoming: true);

    [RelayCommand]
    private Task PlayTestAsync() => RunTestAsync(true);

    private async Task RunTestAsync(bool play, bool incoming = false)
    {
        if (Testing)
            return;

        if (!play)
            ClearTest();
        var source = incoming ? "incoming audio" : TestSource;
        var receiver = IsReceiving;
        var monitor = SelectedMonitor;
        var clip = _clip;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        var token = operation.Token;
        Testing = true;
        try
        {
            if (play)
            {
                if (clip == null || string.IsNullOrEmpty(monitor))
                {
                    TestStatus = "Record a clip and select headphones or speakers first.";
                    return;
                }
                TestStatus = $"Playing on {monitor}";
                await Task.Run(() => MicrophoneTest.PlayAsync(clip, monitor, token), token);
                token.ThrowIfCancellationRequested();
                TestStatus = "Playback finished.";
            }
            else
            {
                if (string.IsNullOrEmpty(source))
                {
                    TestStatus = "Select a microphone first.";
                    return;
                }
                var route = GetMicrophoneSettings();
                if (incoming && (route is not { Receive: true } || route != _savedMicrophone || IncomingTest == null))
                {
                    TestStatus = "Save Receive on this PC and Send on the other PC, then reopen General.";
                    return;
                }
                if (!incoming && receiver && UseVbCable)
                    VbCableOutput.FindDevice(VbCableOutput.Devices(), SelectedCable ?? VbCableOutput.Standard);
                TestStatus = $"Recording {source} for {MicrophoneTest.Seconds} seconds…";
                var progress = new Progress<int>(peak =>
                {
                    if (_operation == operation && !token.IsCancellationRequested)
                        Level = Math.Clamp(100 + 40 * Math.Log10(Math.Max(1, peak) / 32768.0), 0, 100);
                });
                var recorded = incoming
                    ? await IncomingTest!.RecordAsync(route!, progress, token)
                    : await Task.Run(() => RecordAudio(source, receiver, progress, token), token);
                token.ThrowIfCancellationRequested();
                _clip = recorded;
                HasRecording = true;
                bool silent = MicrophoneTest.Peak(recorded) < 32;
                TestStatus = (incoming, silent) switch
                {
                    (true, true) => "Audio packets received, but the signal is silent. Check the sending microphone and mute.",
                    (true, false) => $"Incoming signal detected. Play the clip or test {TestSource} next.",
                    (_, true) => $"No signal on {source}. Check the input, mute and sharing settings.",
                    _ => $"Clip ready from {source}. Use headphones to avoid feedback."
                };
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            TestStatus = "";
        }
        catch (Exception e)
        {
            TestStatus = token.IsCancellationRequested ? "" : $"Test failed. {e.Message}";
        }
        finally
        {
            _operation = null;
            Testing = false;
            Level = 0;
        }
    }
}
