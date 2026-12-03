using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.CoreAudioApi;

namespace MultiBtAudio;

public partial class MainWindow : Window
{
    sealed record SourceOption(string Name, MMDevice Device);

    readonly MMDeviceEnumerator _enumerator = new();
    readonly AudioEngine _engine = new();
    readonly Settings _settings = Settings.Load();
    readonly ObservableCollection<SpeakerItem> _speakers = new();
    readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(40) };
    readonly DispatcherTimer _reloadDebounce = new() { Interval = TimeSpan.FromMilliseconds(600) };
    readonly DeviceWatcher _watcher;
    List<SourceOption> _sources = new();
    List<MMDevice> _bluetooth = new();
    double _level;
    bool _loading;

    public MainWindow()
    {
        InitializeComponent();
        SpeakerList.ItemsSource = _speakers;
        _meter.Tick += (_, _) => UpdateMeter();
        _reloadDebounce.Tick += (_, _) => { _reloadDebounce.Stop(); ReloadDevices(); };
        _watcher = new DeviceWatcher(() => Dispatcher.BeginInvoke(() => { _reloadDebounce.Stop(); _reloadDebounce.Start(); }));
        _enumerator.RegisterEndpointNotificationCallback(_watcher);
        Closing += (_, _) =>
        {
            _enumerator.UnregisterEndpointNotificationCallback(_watcher);
            _engine.Dispose();
        };
        ReloadDevices();
        _meter.Start();
    }

    MMDevice? Source => (SourceBox.SelectedItem as SourceOption)?.Device;

    void ReloadDevices()
    {
        var all = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active | DeviceState.Unplugged).ToList();
        _bluetooth = all.Where(AudioDevices.IsBluetoothSpeaker)
                        .OrderByDescending(d => d.State == DeviceState.Active)
                        .ThenBy(d => d.FriendlyName)
                        .ToList();
        _sources = all.Where(d => d.State == DeviceState.Active && !AudioDevices.IsBluetoothSpeaker(d))
                      .Select(d => new SourceOption(d.FriendlyName, d))
                      .ToList();

        _loading = true;
        var previous = Source?.ID ?? _settings.SourceId;
        var defaultId = _enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            ? _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID
            : null;
        SourceBox.ItemsSource = _sources;
        SourceBox.SelectedItem = _sources.FirstOrDefault(s => s.Device.ID == previous)
                                 ?? _sources.FirstOrDefault(s => s.Device.ID == defaultId)
                                 ?? _sources.FirstOrDefault();
        _loading = false;

        BuildSpeakerList();
        if (_engine.IsRunning) StartEngine();
    }

    void BuildSpeakerList()
    {
        _speakers.Clear();
        foreach (var device in _bluetooth)
        {
            _speakers.Add(new SpeakerItem(device,
                _settings.Enabled.GetValueOrDefault(device.ID, false),
                _settings.Delays.GetValueOrDefault(device.ID, 0),
                OnDelayChanged, OnEnabledChanged));
        }
        EmptyState.Visibility = _speakers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateHeadline();
    }

    void OnSourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Source == null) return;
        _settings.SourceId = Source.ID;
        _settings.Save();
        if (_engine.IsRunning) StartEngine();
    }

    void OnDelayChanged(SpeakerItem s)
    {
        _settings.Delays[s.Id] = s.Delay;
        _settings.Save();
        _engine.SetDelay(s.Id, s.Delay);
    }

    void OnEnabledChanged(SpeakerItem s)
    {
        _settings.Enabled[s.Id] = s.Enabled;
        _settings.Save();
        if (_engine.IsRunning) StartEngine();
        UpdateHeadline();
    }

    void OnStartStop(object sender, RoutedEventArgs e)
    {
        if (_engine.IsRunning) _engine.Stop();
        else StartEngine();
        UpdateHeadline();
    }

    void OnClickToggle(object sender, RoutedEventArgs e) => _engine.ClickMode = ClickToggle.IsChecked == true;

    void OnOpenBluetoothSettings(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });

    void StartEngine()
    {
        var targets = _speakers.Where(s => s.Enabled).Select(s => (s.Device, s.Delay)).ToList();
        if (Source == null || targets.Count == 0)
        {
            _engine.Stop();
            UpdateHeadline(Source == null ? "No sound source found on this PC." : "Turn on at least one speaker to start.");
            return;
        }
        try
        {
            _engine.Start(Source, targets);
        }
        catch (Exception ex)
        {
            UpdateHeadline("Couldn't start: " + ex.Message);
            return;
        }
        UpdateHeadline();
    }

    void UpdateHeadline(string? message = null)
    {
        int on = _speakers.Count(s => s.Enabled);
        bool running = _engine.IsRunning;
        string plural = on == 1 ? "" : "s";
        Headline.Text = message ?? (running
            ? $"Playing on {on} speaker{plural}. Your PC speakers stay muted until you stop."
            : on == 0 ? "Turn on the speakers you want to play on." : $"{on} speaker{plural} selected.");

        StartButton.Content = running ? "Stop" : "Start";
        StartButton.Background = (Brush)FindResource(running ? "Glow" : "Ink");
        StartButton.Foreground = (Brush)FindResource(running ? "Ink" : "Surface");
    }

    void UpdateMeter()
    {
        _level = Math.Max(_engine.Level, _level * 0.82);
        _engine.Level = 0;
        bool running = _engine.IsRunning;

        foreach (var s in _speakers)
        {
            if (!s.Connected) continue;
            s.Glow = !s.Enabled ? 0 : running ? 0.18 + 0.82 * Math.Min(1, _level * 1.6) * (s.Volume / 100) : 0.12;
            s.Status = !s.Enabled ? "Off" : running ? (_engine.ClickMode ? "Ticking" : "Playing") : "Ready";
        }
    }
}
