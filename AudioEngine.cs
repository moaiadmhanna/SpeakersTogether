using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MultiBtAudio;

sealed class AudioEngine : IDisposable
{
    readonly List<OutputChannel> _channels = new();
    WasapiLoopbackCapture? _capture;
    MMDevice? _source;
    bool _sourceWasMuted;
    string? _previousDefaultId;
    Thread? _clickThread;
    volatile bool _clickMode;
    volatile bool _running;

    public float Level;
    public bool IsRunning => _running;

    public bool ClickMode
    {
        get => _clickMode;
        set
        {
            _clickMode = value;
            if (value && _running && _clickThread is not { IsAlive: true }) StartClickThread();
        }
    }

    public void Start(MMDevice source, IEnumerable<(MMDevice Device, int DelayMs)> targets)
    {
        Stop();
        _source = source;
        _capture = new WasapiLoopbackCapture(source);
        var format = _capture.WaveFormat;

        try
        {
            foreach (var (device, delay) in targets)
                _channels.Add(new OutputChannel(device, format, delay));

            _sourceWasMuted = source.AudioEndpointVolume.Mute;
            source.AudioEndpointVolume.Mute = true;

            using var enumerator = new MMDeviceEnumerator();
            var currentDefault = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID;
            if (currentDefault != source.ID)
            {
                _previousDefaultId = currentDefault;
                AudioDevices.SetDefaultOutput(source.ID);
            }

            _capture.DataAvailable += OnCapture;
            foreach (var c in _channels) c.Start();
            _capture.StartRecording();
            _running = true;
            if (_clickMode) StartClickThread();
        }
        catch
        {
            Stop();
            throw;
        }
    }

    public void SetDelay(string deviceId, int ms)
    {
        foreach (var c in _channels)
            if (c.DeviceId == deviceId) c.DelayMs = ms;
    }

    void OnCapture(object? sender, WaveInEventArgs e)
    {
        if (_clickMode) return;
        Feed(e.Buffer, e.BytesRecorded);
    }

    void Feed(byte[] buffer, int count)
    {
        float peak = 0;
        for (int i = 0; i + 4 <= count; i += 4)
            peak = Math.Max(peak, Math.Abs(BitConverter.ToSingle(buffer, i)));
        Level = Math.Max(Level, peak);

        foreach (var c in _channels) c.Write(buffer, count);
    }

    void StartClickThread()
    {
        var format = _capture!.WaveFormat;
        _clickThread = new Thread(() => RunClicks(format)) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _clickThread.Start();
    }

    void RunClicks(WaveFormat format)
    {
        const int chunkMs = 10;
        const int periodMs = 700;
        int rate = format.SampleRate, ch = format.Channels;
        int framesPerChunk = rate * chunkMs / 1000;
        var chunk = new byte[framesPerChunk * ch * 4];
        long frame = 0;
        var clock = Stopwatch.StartNew();
        long sent = 0;

        while (_running && _clickMode)
        {
            for (int f = 0; f < framesPerChunk; f++, frame++)
            {
                double t = (frame % (rate * periodMs / 1000)) / (double)rate;
                float s = t < 0.04 ? (float)(Math.Sin(2 * Math.PI * 1400 * t) * Math.Exp(-t * 90) * 0.8) : 0f;
                for (int c = 0; c < ch; c++)
                    BitConverter.TryWriteBytes(chunk.AsSpan((f * ch + c) * 4), s);
            }
            Feed(chunk, chunk.Length);
            sent += chunkMs;
            int ahead = (int)(sent - clock.ElapsedMilliseconds);
            if (ahead > 0) Thread.Sleep(ahead);
        }
    }

    public void Stop()
    {
        _running = false;
        _clickThread?.Join(200);
        _clickThread = null;

        if (_capture != null)
        {
            _capture.DataAvailable -= OnCapture;
            _capture.StopRecording();
            _capture.Dispose();
            _capture = null;
        }
        foreach (var c in _channels)
            try { c.Dispose(); } catch { }
        _channels.Clear();

        if (_source != null)
        {
            try { _source.AudioEndpointVolume.Mute = _sourceWasMuted; } catch { }
            _source = null;
        }
        if (_previousDefaultId != null)
        {
            try { AudioDevices.SetDefaultOutput(_previousDefaultId); } catch { }
            _previousDefaultId = null;
        }
    }

    public void Dispose() => Stop();
}
