using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using AudioPlayer.Core;

namespace AudioPlayer.Services;

/// <summary>
/// Descarregamento de áudio do YouTube com yt-dlp + ffmpeg.
/// As ferramentas são descarregadas automaticamente para %LOCALAPPDATA%\AudioPlayer\tools na primeira utilização.
/// </summary>
public sealed class YtDownloader
{
    private const string YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    private const string FfmpegUrl = "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static readonly Regex Pct = new(@"\[download\]\s+(\d+(?:\.\d+)?)%", RegexOptions.Compiled);
    private static readonly Regex Item = new(@"\[download\] Downloading (?:item|video) (\d+) of (\d+)", RegexOptions.Compiled);

    public static string YtDlpPath => Path.Combine(AppPaths.Tools, "yt-dlp.exe");
    public static string FfmpegPath => Path.Combine(AppPaths.Tools, "ffmpeg.exe");
    public static bool ToolsReady => File.Exists(YtDlpPath) && File.Exists(FfmpegPath);

    static YtDownloader() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("AUDIOPLAYER/1.0");

    public async Task EnsureToolsAsync(IProgress<(string msg, double pct)> progress, CancellationToken ct)
    {
        if (!File.Exists(YtDlpPath))
        {
            progress.Report((Loc.T("DlGettingYtDlp"), 0));
            await DownloadFile(YtDlpUrl, YtDlpPath, progress, ct);
        }
        if (!File.Exists(FfmpegPath))
        {
            progress.Report((Loc.T("DlGettingFfmpeg"), 0));
            var zip = Path.Combine(AppPaths.Tools, "ffmpeg.zip");
            await DownloadFile(FfmpegUrl, zip, progress, ct);
            using (var za = ZipFile.OpenRead(zip))
            {
                foreach (var e in za.Entries)
                {
                    if (e.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
                        e.Name.Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase))
                        e.ExtractToFile(Path.Combine(AppPaths.Tools, e.Name), true);
                }
            }
            File.Delete(zip);
        }
    }

    private static async Task DownloadFile(string url, string dest, IProgress<(string, double)> progress, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        long? total = resp.Content.Headers.ContentLength;
        var tmp = dest + ".part";
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var fs = File.Create(tmp))
        {
            var buf = new byte[81920];
            long done = 0; int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await fs.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress.Report((Path.GetFileName(dest), done * 100.0 / total.Value));
            }
        }
        File.Move(tmp, dest, true);
    }

    /// <summary>Atualiza o yt-dlp (o YouTube muda com frequência).</summary>
    public async Task<string> UpdateYtDlpAsync(CancellationToken ct)
    {
        if (!File.Exists(YtDlpPath)) return "";
        var (_, output) = await Run(new[] { "-U" }, null, ct);
        return output;
    }

    /// <summary>
    /// Descarrega um URL (vídeo ou playlist) e devolve os caminhos dos ficheiros de áudio criados.
    /// </summary>
    public async Task<List<string>> DownloadAsync(string url, string folder, string format,
        IProgress<(string msg, double pct)> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        var args = new List<string>
        {
            "-x", "--audio-format", format is "wav" or "m4a" ? format : "mp3",
            "--audio-quality", "0",
            "--embed-metadata",
            "--no-mtime", "--newline", "--progress", "--no-colors",
            "--ffmpeg-location", AppPaths.Tools,
            "-o", Path.Combine(folder, "%(title)s.%(ext)s"),
            "--print", "after_move:FILE:%(filepath)s",
            "--yes-playlist",
            url,
        };
        var files = new List<string>();
        string current = "";
        var (code, output) = await Run(args, line =>
        {
            if (line.StartsWith("FILE:")) { files.Add(line[5..].Trim()); return; }
            var mi = Item.Match(line);
            if (mi.Success) current = $"{mi.Groups[1].Value}/{mi.Groups[2].Value}";
            var m = Pct.Match(line);
            if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var p))
                progress.Report(($"{Loc.T("DlDownloading")} {current}", p));
            else if (line.Contains("[ExtractAudio]")) progress.Report((Loc.T("DlConverting") + " " + current, 100));
        }, ct);

        if (code != 0 && files.Count == 0)
            throw new InvalidOperationException(LastLines(output, 6));
        return files.Where(File.Exists).ToList();
    }

    private static string LastLines(string s, int n) =>
        string.Join(Environment.NewLine, s.Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(n));

    private static async Task<(int code, string output)> Run(IEnumerable<string> args, Action<string>? onLine, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(YtDlpPath)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var sb = new StringBuilder();
        void Handle(string? l) { if (l == null) return; lock (sb) sb.AppendLine(l); onLine?.Invoke(l); }
        p.OutputDataReceived += (_, e) => Handle(e.Data);
        p.ErrorDataReceived += (_, e) => Handle(e.Data);
        p.Start();
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        using (ct.Register(() => { try { if (!p.HasExited) p.Kill(true); } catch { } }))
            await p.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        return (p.ExitCode, sb.ToString());
    }
}
