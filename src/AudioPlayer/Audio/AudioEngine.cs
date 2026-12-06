using AudioPlayer.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AudioPlayer.Audio;

/// <summary>Volume master, limitador simples e medidores L/R.</summary>
public sealed class MasterProvider : ISampleProvider
{
    private readonly ISampleProvider _src;
    private float _limGain = 1f;
    public WaveFormat WaveFormat => _src.WaveFormat;
    public volatile float Volume = 1f;
    public volatile bool Limiter = true;
    public float PeakL { get; private set; }
    public float PeakR { get; private set; }
    public float GainReductionDb { get; private set; }

    public MasterProvider(ISampleProvider src) => _src = src;

    public int Read(float[] buffer, int offset, int count)
    {
        int n = _src.Read(buffer, offset, count);
        float v = Volume, pl = 0, pr = 0, minG = 1f;
        const float ceiling = 0.966f; // ≈ -0.3 dBFS
        float release = 1f - 1f / (WaveFormat.SampleRate * 0.15f);
        for (int i = 0; i + 1 < n; i += 2)
        {
            float l = buffer[offset + i] * v, r = buffer[offset + i + 1] * v;
            if (Limiter)
            {
                float a = Math.Max(Math.Abs(l), Math.Abs(r));
                float need = a * _limGain > ceiling ? ceiling / a : 1f;
                _limGain = need < _limGain ? need : 1f - (1f - _limGain) * release;
                l *= _limGain; r *= _limGain;
                if (_limGain < minG) minG = _limGain;
            }
            if (l > 1f) l = 1f; else if (l < -1f) l = -1f;
            if (r > 1f) r = 1f; else if (r < -1f) r = -1f;
            buffer[offset + i] = l; buffer[offset + i + 1] = r;
            pl = Math.Max(pl, Math.Abs(l)); pr = Math.Max(pr, Math.Abs(r));
        }
        PeakL = pl; PeakR = pr;
        GainReductionDb = (float)(20 * Math.Log10(Math.Max(minG, 1e-4f)));
        return n;
    }
}

/// <summary>
/// Motor: 2 decks → misturador → master → saída (Default/WASAPI/ASIO incl. Dante).
/// Tem de ser criado e usado na thread da UI (ASIO precisa de STA).
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private IWavePlayer? _out;
    private MixingSampleProvider? _mixer;
    private MixingSampleProvider? _jam;

    public DeckProvider DeckA { get; private set; } = null!;
    public DeckProvider DeckB { get; private set; } = null!;
    public MasterProvider Master { get; private set; } = null!;
    public int SampleRate { get; private set; }
    public string OutputName { get; private set; } = "";
    public bool OutputOk { get; private set; }
    public string? LastError { get; private set; }
    /// <summary>Driver ASIO aberto neste momento (não deve ser sondado enquanto está em uso).</summary>
    public static string? ActiveAsioDriver { get; private set; }

    public event Action<DeckProvider>? DeckFinished;
    /// <summary>A saída falhou (ex.: dispositivo desligado). Disparado fora da thread da UI.</summary>
    public event Action? OutputLost;

    /// <summary>ID do endpoint WASAPI aberto agora (para saber se a predefinida mudou).</summary>
    public string? CurrentEndpointId { get; private set; }
    /// <summary>A saída escolhida não estava disponível e está a usar-se a predefinida.</summary>
    public bool IsFallback { get; private set; }

    private int _generation;

    public void Start(AppSettings s, IReadOnlyList<OutputDeviceInfo> devices)
    {
        StopOutput();
        var dev = devices.FirstOrDefault(d => d.Kind == s.OutputKind && d.Id == s.OutputId);
        IsFallback = dev == null && s.OutputKind != OutputKind.Default;
        dev ??= devices.First();

        int[] rates = dev.Kind == OutputKind.Asio
            ? new[] { s.SampleRate, 48000, 44100, 96000 }.Distinct().ToArray()
            : new[] { s.SampleRate };

        foreach (var rate in rates)
        {
            try
            {
                Build(rate, s);
                Open(dev, s);
                return;
            }
            catch (Exception ex)
            {
                Log.Error($"Output {dev.Display} @ {rate}", ex);
                LastError = ex.Message;
                StopOutput();
            }
        }

        // Último recurso: saída predefinida, para nunca ficar sem som.
        try
        {
            Build(48000, s);
            Open(devices.First(d => d.Kind == OutputKind.Default), s);
            IsFallback = true;
        }
        catch (Exception ex) { Log.Error("Fallback output", ex); OutputOk = false; LastError = ex.Message; }
    }

    /// <summary>
    /// Troca só o dispositivo de saída, mantendo os decks a tocar (usado quando se ligam/desligam
    /// fones ou a predefinida do Windows muda). Se o escolhido não existir, usa a predefinida.
    /// </summary>
    public void Reopen(AppSettings s, IReadOnlyList<OutputDeviceInfo> devices)
    {
        if (Master == null) { Start(s, devices); return; }
        StopOutput();
        var dev = devices.FirstOrDefault(d => d.Kind == s.OutputKind && d.Id == s.OutputId);
        IsFallback = dev == null && s.OutputKind != OutputKind.Default;
        dev ??= devices.First(d => d.Kind == OutputKind.Default);
        try { Open(dev, s); }
        catch (Exception ex)
        {
            Log.Error("Reopen " + dev.Display, ex);
            LastError = ex.Message;
            StopOutput();
            if (dev.Kind == OutputKind.Default) { OutputOk = false; return; }
            try { Open(devices.First(d => d.Kind == OutputKind.Default), s); IsFallback = true; }
            catch (Exception ex2) { Log.Error("Reopen fallback", ex2); OutputOk = false; LastError = ex2.Message; }
        }
    }

    private void Open(OutputDeviceInfo dev, AppSettings s)
    {
        var (player, endpoint) = CreateOutput(dev, s);
        int gen = ++_generation;
        _out = player;
        _out.Init(new SampleToWaveProvider(Master));
        _out.PlaybackStopped += (_, e) =>
        {
            if (e.Exception == null || gen != _generation) return; // paragem pedida por nós
            Log.Error("Output stopped", e.Exception);
            OutputOk = false; LastError = e.Exception.Message;
            OutputLost?.Invoke();
        };
        _out.Play();
        CurrentEndpointId = endpoint;
        OutputName = dev.Kind == OutputKind.Default && endpoint != null
            ? $"{Loc.T("DeviceDefault")} → {EndpointName(endpoint)}"
            : dev.Display;
        if (IsFallback) OutputName += " (fallback)";
        OutputOk = true; LastError = null;
        ActiveAsioDriver = dev.Kind == OutputKind.Asio ? dev.Id : null;
        Log.Info($"Saída: {OutputName} @ {SampleRate} Hz");
    }

    private static string EndpointName(string id)
    {
        try { using var en = new MMDeviceEnumerator(); return en.GetDevice(id).FriendlyName; }
        catch { return "?"; }
    }

    /// <summary>ID da saída predefinida (multimédia) do Windows, ou null.</summary>
    public static string? DefaultEndpointId()
    {
        try { using var en = new MMDeviceEnumerator(); return en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID; }
        catch { return null; }
    }

    private void Build(int rate, AppSettings s)
    {
        SampleRate = rate;
        DeckA?.Dispose(); DeckB?.Dispose();
        DeckA = new DeckProvider("A", rate);
        DeckB = new DeckProvider("B", rate);
        DeckA.Finished += d => DeckFinished?.Invoke(d);
        DeckB.Finished += d => DeckFinished?.Invoke(d);
        _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(rate, 2)) { ReadFully = true };
        _mixer.AddMixerInput(DeckA);
        _mixer.AddMixerInput(DeckB);
        // modo JAM: um sub-misturador sempre presente onde entram e saem as vozes dos botões
        _jam = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(rate, 2)) { ReadFully = true };
        _mixer.AddMixerInput(_jam);
        Master = new MasterProvider(_mixer) { Volume = (float)s.MasterVolume, Limiter = s.Limiter };
    }

    private static (IWavePlayer player, string? endpointId) CreateOutput(OutputDeviceInfo dev, AppSettings s)
    {
        switch (dev.Kind)
        {
            case OutputKind.Asio:
                var asio = new AsioOut(dev.Id);
                int maxOffset = Math.Max(0, asio.DriverOutputChannelCount - 2);
                asio.ChannelOffset = Math.Clamp(s.AsioChannelOffset, 0, maxOffset);
                return (asio, null);
            case OutputKind.Wasapi:
                using (var en = new MMDeviceEnumerator())
                {
                    var mm = en.GetDevice(dev.Id);
                    return (new WasapiOut(mm, AudioClientShareMode.Shared, true, Math.Max(30, s.LatencyMs)), mm.ID);
                }
            default:
                // Predefinida: abre explicitamente o endpoint multimédia atual, para depois detetarmos mudanças.
                using (var en = new MMDeviceEnumerator())
                {
                    var mm = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                    return (new WasapiOut(mm, AudioClientShareMode.Shared, true, Math.Max(30, s.LatencyMs)), mm.ID);
                }
        }
    }

    /// <summary>Dispara uma voz JAM (pode lançar se o ficheiro não abrir).</summary>
    public PadVoice PlayPad(Models.JamPad pad)
    {
        var v = new PadVoice(pad, SampleRate);
        _jam?.AddMixerInput(v);
        return v;
    }

    public void ApplyMaster(AppSettings s)
    {
        if (Master == null) return;
        Master.Volume = (float)s.MasterVolume;
        Master.Limiter = s.Limiter;
    }

    public void StopOutput()
    {
        ActiveAsioDriver = null;
        CurrentEndpointId = null;
        _generation++;
        try { _out?.Stop(); } catch { }
        try { _out?.Dispose(); } catch { }
        _out = null;
    }

    public void Dispose()
    {
        StopOutput();
        DeckA?.Dispose(); DeckB?.Dispose();
    }
}

/// <summary>Pré-escuta (PFL) da faixa selecionada numa saída WASAPI separada (ex.: auscultadores).</summary>
public sealed class PreviewPlayer : IDisposable
{
    private WasapiOut? _out;
    private AudioFileReader? _reader;
    public bool IsPlaying => _out?.PlaybackState == PlaybackState.Playing;
    public double Position => _reader?.CurrentTime.TotalSeconds ?? 0;

    public bool Play(string deviceId, string path, double from, double gainDb)
    {
        Stop();
        if (string.IsNullOrEmpty(deviceId)) return false;
        try
        {
            using var en = new MMDeviceEnumerator();
            var mm = en.GetDevice(deviceId);
            _reader = new AudioFileReader(path) { CurrentTime = TimeSpan.FromSeconds(from), Volume = DeckProvider.DbToLin(gainDb) };
            _out = new WasapiOut(mm, AudioClientShareMode.Shared, true, 80);
            _out.Init(_reader);
            _out.Play();
            return true;
        }
        catch (Exception ex) { Log.Error("Preview", ex); Stop(); return false; }
    }

    public void Stop()
    {
        try { _out?.Stop(); _out?.Dispose(); } catch { }
        try { _reader?.Dispose(); } catch { }
        _out = null; _reader = null;
    }

    public void Dispose() => Stop();
}
