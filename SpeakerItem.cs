using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using NAudio.CoreAudioApi;

namespace MultiBtAudio;

sealed class SpeakerItem : INotifyPropertyChanged
{
    readonly Action<SpeakerItem> _onDelayChanged;
    readonly Action<SpeakerItem> _onEnabledChanged;
    bool _enabled;
    int _delay;
    double _glow;
    string _status = "";

    public MMDevice Device { get; }
    public string Id => Device.ID;
    public string Name { get; }

    public bool Connected { get; }

    public SpeakerItem(MMDevice device, bool enabled, int delay, Action<SpeakerItem> onDelayChanged, Action<SpeakerItem> onEnabledChanged)
    {
        Device = device;
        Name = CleanName(device.FriendlyName);
        Connected = device.State == DeviceState.Active;
        _enabled = enabled && Connected;
        _delay = delay;
        _onDelayChanged = onDelayChanged;
        _onEnabledChanged = onEnabledChanged;
        _status = Connected ? "" : "Paired, not connected";
        if (Connected)
            device.AudioEndpointVolume.OnVolumeNotification += _ =>
                Application.Current?.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(Volume)));
    }

    public bool Enabled
    {
        get => _enabled;
        set { if (Set(ref _enabled, value)) _onEnabledChanged(this); }
    }

    public int Delay
    {
        get => _delay;
        set { if (Set(ref _delay, value)) _onDelayChanged(this); }
    }

    public double Volume
    {
        get => Connected ? Math.Round(Device.AudioEndpointVolume.MasterVolumeLevelScalar * 100) : 0;
        set
        {
            if (!Connected) return;
            Device.AudioEndpointVolume.Mute = false;
            Device.AudioEndpointVolume.MasterVolumeLevelScalar = (float)(value / 100);
            OnPropertyChanged();
        }
    }

    public double Glow { get => _glow; set => Set(ref _glow, value); }
    public string Status { get => _status; set => Set(ref _status, value); }

    static string CleanName(string friendly)
    {
        int open = friendly.IndexOf('(');
        int close = friendly.LastIndexOf(')');
        if (open < 0 || close <= open) return friendly;
        var inner = friendly[(open + 1)..close].Trim();
        var dash = inner.IndexOf("- ", StringComparison.Ordinal);
        if (dash > 0 && int.TryParse(inner[..dash], out var n)) return $"{inner[(dash + 2)..]} {n}";
        return inner;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
