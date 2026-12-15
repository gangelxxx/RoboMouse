using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoboMouse.App.Services;

namespace RoboMouse.App.ViewModels;

public sealed partial class GeneralPageViewModel
{
    private CancellationTokenSource? _operation;
    private byte[]? _clip;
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
    public string TestHint => IsReceiving
        ? $"Records {TestSource} on this PC. Save both PCs’ settings before testing a remote voice."
        : "Speak into the selected microphone. The test clip stays in memory on this PC.";

    partial void OnSelectedRouteChanged(Route? value) => ClearTest();
    partial void OnSelectedInputChanged(string? value) => ClearTest();
    partial void OnUseVbCableChanged(bool value) => ClearTest();
    partial void OnSelectedCableChanged(string? value)
    {
        ClearTest();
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
        OnPropertyChanged(nameof(TestHint));
    }

    [RelayCommand]
    private void StopTest() => _operation?.Cancel();

    [RelayCommand]
    private Task RecordTestAsync() => RunTestAsync(false);

    [RelayCommand]
    private Task PlayTestAsync() => RunTestAsync(true);

    private async Task RunTestAsync(bool play)
    {
        if (Testing)
            return;

        if (!play)
            ClearTest();
        var source = TestSource;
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
                if (receiver && UseVbCable)
                    VbCableOutput.FindDevice(VbCableOutput.Devices(), SelectedCable ?? VbCableOutput.Standard);
                TestStatus = $"Recording {source} for {MicrophoneTest.Seconds} seconds…";
                var progress = new Progress<int>(peak =>
                {
                    if (_operation == operation && !token.IsCancellationRequested)
                        Level = Math.Clamp(100 + 40 * Math.Log10(Math.Max(1, peak) / 32768.0), 0, 100);
                });
                var recorded = await Task.Run(() => RecordAudio(source, receiver, progress, token), token);
                token.ThrowIfCancellationRequested();
                _clip = recorded;
                HasRecording = true;
                TestStatus = MicrophoneTest.Peak(recorded) < 32
                    ? "No signal detected. Check the input, mute and sharing settings."
                    : "Clip ready. Use headphones to avoid feedback.";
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
