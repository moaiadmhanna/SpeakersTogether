using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace MultiBtAudio;

sealed class OutputChannel : IDisposable
{
    const int CushionMs = 100;
    const int ToleranceMs = 15;

    readonly BufferedWaveProvider _buffer;
    readonly WasapiOut _out;
    readonly int _bytesPerMs;
    double _average = -1;

    public string DeviceId { get; }
    public volatile int DelayMs;

    public OutputChannel(MMDevice device, WaveFormat format, int delayMs)
    {
        DeviceId = device.ID;
        DelayMs = delayMs;
        _buffer = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(format.SampleRate, format.Channels))
        {
            BufferDuration = TimeSpan.FromSeconds(5),
            DiscardOnBufferOverflow = true,
            ReadFully = true,
        };
        _bytesPerMs = Align(_buffer.WaveFormat.AverageBytesPerSecond / 1000);

        ISampleProvider samples = _buffer.ToSampleProvider();
        int deviceRate = device.AudioClient.MixFormat.SampleRate;
        if (deviceRate != format.SampleRate)
            samples = new WdlResamplingSampleProvider(samples, deviceRate);

        _out = new WasapiOut(device, AudioClientShareMode.Shared, true, 60);
        _out.Init(samples);
    }

    public void Start() => _out.Play();

    public void Write(byte[] data, int count)
    {
        int target = CushionMs + DelayMs;
        double buffered = _buffer.BufferedDuration.TotalMilliseconds;
        _average = _average < 0 || buffered < 5 ? buffered : _average + (buffered - _average) * 0.02;

        if (_average < target - ToleranceMs)
        {
            int pad = Align((int)(target - _average) * _bytesPerMs);
            _buffer.AddSamples(new byte[pad], 0, pad);
            _buffer.AddSamples(data, 0, count);
            _average = target;
        }
        else if (_average > target + ToleranceMs)
        {
            int drop = Math.Min(count, Align((int)(_average - target) * _bytesPerMs));
            if (drop < count) _buffer.AddSamples(data, drop, count - drop);
            _average -= drop / (double)_bytesPerMs;
        }
        else
        {
            _buffer.AddSamples(data, 0, count);
        }
    }

    int Align(int bytes) => bytes / _buffer.WaveFormat.BlockAlign * _buffer.WaveFormat.BlockAlign;

    public void Dispose()
    {
        _out.Stop();
        _out.Dispose();
    }
}
