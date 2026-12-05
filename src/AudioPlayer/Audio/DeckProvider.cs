using AudioPlayer.Core;
using AudioPlayer.Models;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AudioPlayer.Audio;

/// <summary>
/// Um deck: lê um ficheiro entre TrimIn e TrimOut, converte para estéreo/taxa do motor,
/// aplica ganho e fade (curva de potência constante). Devolve sempre silêncio quando parado,
/// para nunca ser retirado do misturador.
/// </summary>
public sealed class DeckProvider : ISampleProvider, IDisposable
{
    private readonly object _gate = new();
    private AudioFileReader? _reader;
    private ISampleProvider? _chain;

    private double _positionSec;       // posição atual no ficheiro
    private double _endSec;            // fim (trim out)
    private volatile bool _playing;
    private float _gain = 1f;          // ganho linear (normalização + manual)
    private float _fade = 1f;          // 0..1 parâmetro de fade
    private float _fadeTarget = 1f;
    private float _fadeStep;           // por frame
    private bool _stopAtFadeEnd;

    public string Name { get; }
    public WaveFormat WaveFormat { get; }
    public Track? Track { get; private set; }
    public bool IsPlaying => _playing;
    public bool IsLoaded => _reader != null;
    public bool IsFading => _fade != _fadeTarget;
    public double Position { get { lock (_gate) return _positionSec; } }
    public double End { get { lock (_gate) return _endSec; } }
    public double Remaining => Math.Max(0, End - Position);
    public float Level { get; private set; }

    /// <summary>Disparado (thread de áudio) quando a faixa chega ao fim do trim ou o fade termina em stop.</summary>
    public event Action<DeckProvider>? Finished;

    public DeckProvider(string name, int sampleRate)
    {
        Name = name;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
    }

    public void Load(Track t, double gainDb)
    {
        var reader = new AudioFileReader(t.Path); // pode lançar — chamador trata
        ISampleProvider src = reader;
        if (src.WaveFormat.Channels == 1) src = new MonoToStereoSampleProvider(src);
        else if (src.WaveFormat.Channels > 2) src = new DownmixToStereo(src);
        if (src.WaveFormat.SampleRate != WaveFormat.SampleRate)
            src = new WdlResamplingSampleProvider(src, WaveFormat.SampleRate);

        lock (_gate)
        {
            _playing = false;
            _reader?.Dispose();
            _reader = reader;
            _chain = src;
            Track = t;
            _endSec = t.EffectiveOut;
            _positionSec = Math.Clamp(t.TrimIn, 0, _endSec);
            _reader.CurrentTime = TimeSpan.FromSeconds(_positionSec);
            _gain = DbToLin(gainDb);
            _fade = _fadeTarget = 1f; _fadeStep = 0; _stopAtFadeEnd = false;
        }
    }

    public void Unload()
    {
        lock (_gate)
        {
            _playing = false;
            _reader?.Dispose();
            _reader = null; _chain = null; Track = null;
            _positionSec = _endSec = 0;
        }
    }

    public void Play(double fadeInSeconds = 0)
    {
        lock (_gate)
        {
            if (_reader == null) return;
            if (fadeInSeconds > 0) { _fade = 0; SetFade(1f, fadeInSeconds, false); }
            else { _fade = _fadeTarget = 1f; _fadeStep = 0; _stopAtFadeEnd = false; }
            _playing = true;
        }
    }

    public void Pause() => _playing = false;

    public void Stop()
    {
        lock (_gate)
        {
            _playing = false;
            if (_reader != null && Track != null)
            {
                _positionSec = Track.TrimIn;
                _reader.CurrentTime = TimeSpan.FromSeconds(_positionSec);
            }
        }
    }

    public void FadeOut(double seconds) { lock (_gate) SetFade(0f, seconds, true); }

    public void Seek(double seconds)
    {
        lock (_gate)
        {
            if (_reader == null) return;
            _positionSec = Math.Clamp(seconds, 0, Math.Max(0, _endSec - 0.05));
            _reader.CurrentTime = TimeSpan.FromSeconds(_positionSec);
        }
    }

    public void SetGainDb(double db) { lock (_gate) _gain = DbToLin(db); }
    public void SetEnd(double end) { lock (_gate) _endSec = end; }

    private void SetFade(float target, double seconds, bool stopAtEnd)
    {
        _fadeTarget = target;
        _stopAtFadeEnd = stopAtEnd;
        double frames = Math.Max(1, seconds * WaveFormat.SampleRate);
        _fadeStep = (float)(Math.Abs(target - _fade) / frames);
        if (seconds <= 0) { _fade = target; _fadeStep = 0; }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        bool finished = false;
        float peak = 0;
        lock (_gate)
        {
            if (!_playing || _chain == null)
            {
                Array.Clear(buffer, offset, count);
                Level = 0;
                return count;
            }

            int framesLeft = (int)Math.Max(0, (_endSec - _positionSec) * WaveFormat.SampleRate);
            int want = Math.Min(count, framesLeft * 2);
            int got = 0;
            if (want > 0)
            {
                try { got = _chain.Read(buffer, offset, want); }
                catch (Exception ex) { Log.Error("Deck read " + Name, ex); got = 0; }
            }

            for (int i = 0; i < got; i += 2)
            {
                if (_fade != _fadeTarget)
                {
                    _fade = _fade < _fadeTarget ? Math.Min(_fadeTarget, _fade + _fadeStep) : Math.Max(_fadeTarget, _fade - _fadeStep);
                }
                // potência constante: sin(p·π/2)
                float g = _gain * (float)Math.Sin(_fade * Math.PI / 2);
                float l = buffer[offset + i] * g, r = buffer[offset + i + 1] * g;
                buffer[offset + i] = l; buffer[offset + i + 1] = r;
                float a = Math.Max(Math.Abs(l), Math.Abs(r));
                if (a > peak) peak = a;
            }
            if (got < count) Array.Clear(buffer, offset + got, count - got);

            _positionSec += got / 2.0 / WaveFormat.SampleRate;
            Level = peak;

            if (_stopAtFadeEnd && _fade <= 0f) { _playing = false; finished = true; }
            else if (got < want || _positionSec >= _endSec - 0.001) { _playing = false; finished = true; }
        }
        if (finished) { try { Finished?.Invoke(this); } catch (Exception ex) { Log.Error("Deck finished", ex); } }
        return count;
    }

    public static float DbToLin(double db) => (float)Math.Pow(10, db / 20.0);

    public void Dispose() => Unload();
}

/// <summary>Downmix simples de N canais para estéreo (canais pares→L, ímpares→R).</summary>
internal sealed class DownmixToStereo : ISampleProvider
{
    private readonly ISampleProvider _src;
    private float[] _buf = Array.Empty<float>();
    private readonly int _ch;
    public WaveFormat WaveFormat { get; }
    public DownmixToStereo(ISampleProvider src)
    {
        _src = src; _ch = src.WaveFormat.Channels;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(src.WaveFormat.SampleRate, 2);
    }
    public int Read(float[] buffer, int offset, int count)
    {
        int frames = count / 2;
        int need = frames * _ch;
        if (_buf.Length < need) _buf = new float[need];
        int got = _src.Read(_buf, 0, need);
        int gotFrames = got / _ch;
        float norm = 2f / _ch;
        for (int f = 0; f < gotFrames; f++)
        {
            float l = 0, r = 0;
            for (int c = 0; c < _ch; c++) { if ((c & 1) == 0) l += _buf[f * _ch + c]; else r += _buf[f * _ch + c]; }
            buffer[offset + f * 2] = l * norm; buffer[offset + f * 2 + 1] = r * norm;
        }
        return gotFrames * 2;
    }
}
