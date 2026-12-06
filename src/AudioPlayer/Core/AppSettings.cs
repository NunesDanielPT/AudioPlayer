using System.IO;
using System.Text.Json;

namespace AudioPlayer.Core;

public enum OutputKind { Default, Wasapi, Asio }
public enum EndAction { Stop, Next }
public enum AutoMixMode { PlaylistOrder, SameGenre, Similar }

/// <summary>Definições globais da aplicação (guardadas em %LOCALAPPDATA%\AudioPlayer\settings.json).</summary>
public sealed class AppSettings
{
    // Geral
    public string Language { get; set; } = "pt";
    public string DownloadFolder { get; set; } = AppPaths.DefaultDownloads;
    public string DownloadFormat { get; set; } = "mp3"; // mp3 | wav | m4a
    public bool CheckUpdates { get; set; } = true;
    public bool ShowTutorialOnStart { get; set; } = true;
    public List<string> RecentProjects { get; set; } = new();

    // Áudio
    public OutputKind OutputKind { get; set; } = OutputKind.Default;
    public string OutputId { get; set; } = "";
    public int AsioChannelOffset { get; set; } = 0;
    public int SampleRate { get; set; } = 48000;
    public int LatencyMs { get; set; } = 100;
    public bool PreferDante { get; set; } = true;
    public string PreviewDeviceId { get; set; } = ""; // pré-escuta (WASAPI), vazio = desligado
    public double MasterVolume { get; set; } = 1.0;
    public bool Limiter { get; set; } = true;

    // Loudness
    public bool Normalize { get; set; } = false;
    public double TargetLufs { get; set; } = -14.0;
    public double MaxPeakDb { get; set; } = -1.0;
    public bool AutoAnalyze { get; set; } = true;

    // Automix
    public bool AutoMix { get; set; } = false;
    public AutoMixMode MixMode { get; set; } = AutoMixMode.SameGenre;
    public double CrossfadeSeconds { get; set; } = 8.0;
    public bool SmartMixPoints { get; set; } = true;
    public bool AlignBeats { get; set; } = true;       // crossfade em compassos inteiros, a começar numa batida   // usa os pontos de saída/entrada da análise
    public bool AutoTrimSilence { get; set; } = true;  // aplica trim aos silêncios ao analisar
    public EndAction EndAction { get; set; } = EndAction.Stop; // sem automix
    public double FadeOutSeconds { get; set; } = 3.0;

    // Companion
    public bool CompanionEnabled { get; set; } = true;
    public int OscPort { get; set; } = 9100;
    public int HttpPort { get; set; } = 9101;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile), Json) ?? new();
        }
        catch (Exception ex) { Log.Error("Settings.Load", ex); }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var tmp = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, AppPaths.SettingsFile, true);
        }
        catch (Exception ex) { Log.Error("Settings.Save", ex); }
    }

    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, Json), Json)!;

    public void AddRecent(string path)
    {
        RecentProjects.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        RecentProjects.Insert(0, path);
        if (RecentProjects.Count > 10) RecentProjects.RemoveRange(10, RecentProjects.Count - 10);
    }
}
