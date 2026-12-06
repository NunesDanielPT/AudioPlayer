using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AudioPlayer.Core;
using NAudio.Wave;

namespace AudioPlayer.Analysis;

public sealed class AnalysisResult
{
    public double Duration { get; set; }
    public double IntegratedLufs { get; set; }
    public double PeakDb { get; set; }
    public double RmsDb { get; set; }
    public double Bpm { get; set; }
    public double FirstAudible { get; set; }
    public double LastAudible { get; set; }
    public double MixOut { get; set; }
    public double Energy { get; set; }       // 0..1, para o modo "Semelhante"
    public double BeatOffset { get; set; }   // s, primeira batida da grelha
    public float[] Peaks { get; set; } = Array.Empty<float>();
}

/// <summary>
/// Análise offline: loudness integrada EBU R128 / ITU-R BS.1770-4 (K-weighting + gating),
/// pico, RMS, BPM (envolvente de onsets + autocorrelação), silêncios no início/fim,
/// ponto de saída sugerido para a mistura e forma de onda.
/// </summary>
public static class AudioAnalyzer
{
    public const int WaveformBins = 1500;
    private const int CacheVersion = 3;

    public static AnalysisResult Analyze(string path, CancellationToken ct = default)
    {
        var cached = TryCache(path);
        if (cached != null) return cached;

        using var reader = new AudioFileReader(path);
        int sr = reader.WaveFormat.SampleRate;
        int ch = reader.WaveFormat.Channels;
        double totalSec = reader.TotalTime.TotalSeconds;

        // K-weighting por canal
        var kf = new KWeighting[ch];
        for (int c = 0; c < ch; c++) kf[c] = new KWeighting(sr);

        int sub = sr / 10;                       // sub-blocos de 100 ms
        var subMs = new List<double>();          // média quadrática K-weighted (soma de canais) por sub-bloco
        var subRms = new List<double>();         // RMS não ponderado por sub-bloco (para silêncios)
        double subAccK = 0, subAccRaw = 0; int subCount = 0;

        // onset envelope a ~100 fps
        int hop = Math.Max(1, sr / 100);
        var env = new List<float>();
        double hopAcc = 0; int hopCount = 0;

        long totalFrames = (long)(totalSec * sr) + 1;
        long framesPerBin = Math.Max(1, totalFrames / WaveformBins);
        var peaks = new List<float>(WaveformBins + 8);
        float binPeak = 0; long binCount = 0;

        double peak = 0, sumSq = 0; long nSamples = 0;
        var buf = new float[sr * ch];            // 1 s
        int read;
        while ((read = reader.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            int frames = read / ch;
            for (int f = 0; f < frames; f++)
            {
                double kSum = 0, mono = 0, frameAbs = 0;
                for (int c = 0; c < ch; c++)
                {
                    float x = buf[f * ch + c];
                    double y = kf[c].Process(x);
                    kSum += y * y;
                    mono += x;
                    double a = Math.Abs(x);
                    if (a > frameAbs) frameAbs = a;
                    sumSq += x * (double)x;
                }
                nSamples += ch;
                if (frameAbs > peak) peak = frameAbs;
                mono /= ch;

                subAccK += kSum; subAccRaw += mono * mono; subCount++;
                if (subCount == sub)
                {
                    subMs.Add(subAccK / sub); subRms.Add(Math.Sqrt(subAccRaw / sub));
                    subAccK = subAccRaw = 0; subCount = 0;
                }

                hopAcc += mono * mono; hopCount++;
                if (hopCount == hop) { env.Add((float)(hopAcc / hop)); hopAcc = 0; hopCount = 0; }

                if (frameAbs > binPeak) binPeak = (float)frameAbs;
                if (++binCount >= framesPerBin) { peaks.Add(binPeak); binPeak = 0; binCount = 0; }
            }
        }
        if (binCount > 0) peaks.Add(binPeak);
        if (subCount > sub / 2) { subMs.Add(subAccK / subCount); subRms.Add(Math.Sqrt(subAccRaw / subCount)); }

        var res = new AnalysisResult
        {
            Duration = totalSec,
            PeakDb = ToDb(peak),
            RmsDb = ToDb(Math.Sqrt(sumSq / Math.Max(1, nSamples))),
            IntegratedLufs = Integrated(subMs),
            Peaks = peaks.ToArray(),
        };

        // Silêncios: limiar -50 dBFS (RMS 100 ms)
        double thr = Math.Pow(10, -50 / 20.0);
        int first = subRms.FindIndex(v => v > thr);
        int last = subRms.FindLastIndex(v => v > thr);
        res.FirstAudible = first < 0 ? 0 : Math.Max(0, first * 0.1 - 0.05);
        res.LastAudible = last < 0 ? totalSec : Math.Min(totalSec, (last + 1) * 0.1 + 0.1);

        res.MixOut = FindMixOut(subMs, res.IntegratedLufs, res.LastAudible);
        var onset = Onsets(env.ToArray());
        res.Bpm = EstimateBpm(onset);
        res.BeatOffset = res.Bpm > 0 ? BeatPhase(onset, res.Bpm, totalSec) : 0;
        res.Energy = Math.Clamp((res.IntegratedLufs + 30) / 25.0, 0, 1);

        SaveCache(path, res);
        return res;
    }

    /// <summary>BS.1770: blocos de 400 ms com 75 % de sobreposição, gate absoluto -70 e relativo -10 LU.</summary>
    private static double Integrated(List<double> subMs)
    {
        if (subMs.Count < 4) return -70;
        var blocks = new List<double>(subMs.Count);
        for (int i = 0; i + 3 < subMs.Count; i++)
            blocks.Add((subMs[i] + subMs[i + 1] + subMs[i + 2] + subMs[i + 3]) / 4.0);

        static double L(double z) => -0.691 + 10 * Math.Log10(Math.Max(z, 1e-12));
        var abs = blocks.Where(z => L(z) > -70).ToList();
        if (abs.Count == 0) return -70;
        double rel = L(abs.Average()) - 10;
        var gated = abs.Where(z => L(z) > rel).ToList();
        return gated.Count == 0 ? -70 : Math.Round(L(gated.Average()), 1);
    }

    /// <summary>
    /// Ponto de saída: procura, nos últimos 45 s antes do fim audível, onde a loudness (janela de 3 s)
    /// cai 8 LU abaixo da integrada — o início do "outro". Se não houver queda, usa o fim audível.
    /// </summary>
    private static double FindMixOut(List<double> subMs, double integrated, double lastAudible)
    {
        int lastIdx = Math.Min(subMs.Count - 1, (int)(lastAudible * 10));
        int startIdx = Math.Max(30, lastIdx - 450);
        const int win = 30;
        double thr = integrated - 8;
        double mixOut = lastAudible;
        for (int i = lastIdx; i >= startIdx; i--)
        {
            double sum = 0; int n = 0;
            for (int k = Math.Max(0, i - win); k <= i; k++) { sum += subMs[k]; n++; }
            double l = -0.691 + 10 * Math.Log10(Math.Max(sum / n, 1e-12));
            if (l > thr) { mixOut = Math.Min(lastAudible, (i + 1) * 0.1); break; }
        }
        return mixOut;
    }

    /// <summary>Envolvente de onsets (fluxo positivo de energia em log), 100 fps.</summary>
    private static double[] Onsets(float[] energy)
    {
        var on = new double[energy.Length];
        if (energy.Length < 2) return on;
        double prev = Math.Log10(energy[0] + 1e-9);
        for (int i = 1; i < energy.Length; i++)
        {
            double e = Math.Log10(energy[i] + 1e-9);
            on[i] = Math.Max(0, e - prev);
            prev = e;
        }
        return on;
    }

    /// <summary>Fase da grelha de batidas: o deslocamento que mais coincide com os onsets em toda a faixa.</summary>
    private static double BeatPhase(double[] onFull, double bpm, double totalSec)
    {
        const double fps = 100.0;
        double period = fps * 60 / bpm;
        int steps = Math.Max(1, (int)period);
        double best = double.MinValue; int bestPhase = 0;
        for (int ph = 0; ph < steps; ph++)
        {
            double sum = 0;
            for (double k = ph; k < onFull.Length; k += period)
            {
                int i = (int)k;
                // pequena janela de ±1 frame para tolerar arredondamentos
                sum += onFull[i] + 0.5 * ((i > 0 ? onFull[i - 1] : 0) + (i + 1 < onFull.Length ? onFull[i + 1] : 0));
            }
            if (sum > best) { best = sum; bestPhase = ph; }
        }
        return Math.Round(bestPhase / fps, 3);
    }

    /// <summary>BPM por autocorrelação da envolvente de onsets, 100 fps (usa até 90 s do meio da faixa).</summary>
    private static double EstimateBpm(double[] onFull)
    {
        const double fps = 100.0;
        if (onFull.Length < fps * 10) return 0;
        int len = (int)Math.Min(onFull.Length, fps * 90);
        int start = Math.Max(0, (onFull.Length - len) / 2);
        var on = new double[len];
        Array.Copy(onFull, start, on, 0, len);
        double mean = on.Average();
        for (int i = 0; i < len; i++) on[i] -= mean;

        int minLag = (int)(fps * 60 / 180), maxLag = (int)(fps * 60 / 70);
        double best = double.MinValue; int bestLag = 0;
        for (int lag = minLag; lag <= maxLag; lag++)
        {
            double s = 0;
            for (int i = 0; i + lag < len; i++) s += on[i] * on[i + lag];
            // ligeira preferência por andamentos perto de 120 BPM
            double bpm = 60 * fps / lag;
            s *= Math.Exp(-0.5 * Math.Pow(Math.Log2(bpm / 120.0) / 1.0, 2));
            if (s > best) { best = s; bestLag = lag; }
        }
        if (bestLag == 0) return 0;
        // interpolação parabólica para resolução abaixo de 1 frame
        double Ac(int lag) { double s = 0; for (int i = 0; i + lag < len; i++) s += on[i] * on[i + lag]; return s; }
        double y0 = Ac(bestLag - 1), y1 = Ac(bestLag), y2 = Ac(bestLag + 1);
        double denom = y0 - 2 * y1 + y2;
        double refined = bestLag + (Math.Abs(denom) > 1e-12 ? Math.Clamp(0.5 * (y0 - y2) / denom, -0.5, 0.5) : 0);
        double result = 60 * fps / refined;
        while (result < 80) result *= 2;
        while (result > 170) result /= 2;
        return Math.Round(result, 1);
    }

    private static double ToDb(double lin) => lin <= 1e-9 ? -90 : Math.Round(20 * Math.Log10(lin), 1);

    // ---------- cache ----------
    private static string CacheFile(string path)
    {
        var fi = new FileInfo(path);
        var key = $"{CacheVersion}|{fi.FullName.ToLowerInvariant()}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(AppPaths.Cache, hash + ".json");
    }

    private static AnalysisResult? TryCache(string path)
    {
        try
        {
            var f = CacheFile(path);
            return File.Exists(f) ? JsonSerializer.Deserialize<AnalysisResult>(File.ReadAllText(f)) : null;
        }
        catch { return null; }
    }

    private static void SaveCache(string path, AnalysisResult r)
    {
        try { File.WriteAllText(CacheFile(path), JsonSerializer.Serialize(r)); } catch { }
    }

    /// <summary>Carrega só a forma de onda (cache) sem reanalisar.</summary>
    public static float[]? CachedPeaks(string path) => TryCache(path)?.Peaks;
}

/// <summary>Filtro K-weighting (BS.1770) para qualquer taxa de amostragem.</summary>
internal sealed class KWeighting
{
    private readonly Biquad _shelf, _hp;
    public KWeighting(int fs)
    {
        // Coeficientes por transformação bilinear (como no libebur128) — exatos a 48 kHz e válidos noutras taxas.
        {
            double f0 = 1681.974450955533, G = 3.999843853973347, Q = 0.7071752369554196;
            double K = Math.Tan(Math.PI * f0 / fs), Vh = Math.Pow(10, G / 20), Vb = Math.Pow(Vh, 0.4996667741545416);
            double a0 = 1 + K / Q + K * K;
            _shelf = new Biquad((Vh + Vb * K / Q + K * K) / a0, 2 * (K * K - Vh) / a0, (Vh - Vb * K / Q + K * K) / a0,
                                2 * (K * K - 1) / a0, (1 - K / Q + K * K) / a0);
        }
        {
            double f0 = 38.13547087602444, Q = 0.5003270373238773;
            double K = Math.Tan(Math.PI * f0 / fs), d = 1 + K / Q + K * K;
            _hp = new Biquad(1, -2, 1, 2 * (K * K - 1) / d, (1 - K / Q + K * K) / d);
        }
    }
    public double Process(double x) => _hp.Process(_shelf.Process(x));
}

internal sealed class Biquad
{
    private readonly double b0, b1, b2, a1, a2;
    private double z1, z2;
    public Biquad(double b0, double b1, double b2, double a1, double a2) { this.b0 = b0; this.b1 = b1; this.b2 = b2; this.a1 = a1; this.a2 = a2; }
    public double Process(double x)
    {
        double y = b0 * x + z1;
        z1 = b1 * x - a1 * y + z2;
        z2 = b2 * x - a2 * y;
        return y;
    }
}
