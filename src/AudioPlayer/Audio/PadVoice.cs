using AudioPlayer.Core;
using AudioPlayer.Models;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AudioPlayer.Audio;

/// <summary>
/// Uma voz do modo JAM: toca o excerto [Start, End] de um ficheiro, com fade in/out, ganho e loop opcional.
/// Quando termina devolve menos amostras do que pedido e o misturador retira-a sozinho.
/// </summary>
public sealed class PadVoice : ISampleProvider, IDisposable
{
    private readonly object _gate = new();
    private readonly AudioFileReader _reader;
    private readonly ISampleProvider _chain;
    private readonly double _start, _end;
    private readonly bool _loop;
    private readonly float _gain;
    private readonly int _fadeInFrames;
    private readonly float _fadeOutSec;
    private double _pos;
    private long _framesPlayed;
    private float _fade = 1f, _fadeStep;
    private bool _stopping, _done;

    public JamPad Pad { get; }
    public WaveFormat WaveFormat { get; }
    public double Position { get { lock (_gate) return _pos; } }
    public double Remaining => Math.Max(0, _end - Position);
    public bool IsDone => _done;

    public PadVoice(JamPad pad, int sampleRate)
    {
        Pad = pad;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
        _reader = new AudioFileReader(pad.Path);
        ISampleProvider src = _reader;
        if (src.WaveFormat.Channels == 1) src = new MonoToStereoSampleProvider(src);
        else if (src.WaveFormat.Channels > 2) src = new DownmixToStereo(src);
        if (src.WaveFormat.SampleRate != sampleRate) src = new WdlResamplingSampleProvider(src, sampleRate);
        _chain = src;

        double total = _reader.TotalTime.TotalSeconds;
        _start = Math.Clamp(pad.Start, 0, Math.Max(0, total - 0.05));
        _end = pad.End > _start ? Math.Min(pad.End, total) : total;
        _loop = pad.Mode == PadMode.Loop;
        _gain = DeckProvider.DbToLin(pad.GainDb);
        _fadeInFrames = (int)(pad.FadeIn * sampleRate);
        _fadeOutSec = (float)Math.Max(0.01, pad.FadeOut);
        _reader.CurrentTime = TimeSpan.FromSeconds(_start);
        _pos = _start;
        if (_fadeInFrames > 0) { _fade = 0; _fadeStep = 1f / _fadeInFrames; }
    }

    /// <summary>Para com o fade out do botão.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (_stopping) return;
            _stopping = true;
            _fadeStep = _fade / (float)(_fadeOutSec * WaveFormat.SampleRate);
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        lock (_gate)
        {
            if (_done) return 0;
            int written = 0, emptyLoops = 0;
            while (written < count)
            {
                // fade out automático no fim do excerto (se não for loop)
                if (!_loop && !_stopping && _end - _pos <= _fadeOutSec && Pad.FadeOut > 0.0)
                {
                    _stopping = true;
                    _fadeStep = _fade / (float)Math.Max(1, (_end - _pos) * WaveFormat.SampleRate);
                }

                int framesLeft = (int)Math.Max(0, (_end - _pos) * WaveFormat.SampleRate);
                int want = Math.Min(count - written, framesLeft * 2);
                int got = 0;
                if (want > 0)
                {
                    try { got = _chain.Read(buffer, offset + written, want); } catch (Exception ex) { Log.Error("Pad read", ex); }
                }
                for (int i = 0; i < got; i += 2)
                {
                    if (_stopping) _fade = Math.Max(0, _fade - _fadeStep);
                    else if (_fade < 1f) _fade = Math.Min(1f, _fade + _fadeStep);
                    float g = _gain * (float)Math.Sin(_fade * Math.PI / 2);
                    buffer[offset + written + i] *= g;
                    buffer[offset + written + i + 1] *= g;
                }
                written += got;
                _pos += got / 2.0 / WaveFormat.SampleRate;
                _framesPlayed += got / 2;

                if (_stopping && _fade <= 0f) { _done = true; break; }
                if (got < want || _pos >= _end - 0.0005)
                {
                    if (_loop && !_stopping)
                    {
                        _reader.CurrentTime = TimeSpan.FromSeconds(_start);
                        _pos = _start;
                        if (got == 0 && ++emptyLoops > 2) { _done = true; break; } // excerto vazio/ilegível
                        continue;
                    }
                    _done = true; break;
                }
                if (got == 0) { _done = true; break; }
            }
            return written;
        }
    }

    public void Dispose()
    {
        try { _reader.Dispose(); } catch { }
    }
}
