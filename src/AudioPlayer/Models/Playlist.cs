using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using AudioPlayer.Core;

namespace AudioPlayer.Models;

/// <summary>Como uma stack toca.</summary>
public enum PlayMode { PlayToEnd, LoopSequential, LoopShuffle, SingleTrack }

/// <summary>Uma stack (playlist) com o seu modo de reprodução.</summary>
public sealed class Playlist : ObservableObject
{
    private string _name = "Playlist";
    private PlayMode _mode = PlayMode.PlayToEnd;
    public string Name { get => _name; set => Set(ref _name, value); }
    public PlayMode Mode { get => _mode; set { if (Set(ref _mode, value)) OnPropertyChanged(nameof(ModeIcon)); } }
    [System.Text.Json.Serialization.JsonIgnore]
    public string ModeIcon => Mode switch
    {
        PlayMode.LoopSequential => "🔁", PlayMode.LoopShuffle => "🔀", PlayMode.SingleTrack => "①", _ => "⏭",
    };
    public ObservableCollection<Track> Tracks { get; set; } = new();
}

/// <summary>Ficheiro de projeto (.audioplayer, JSON).</summary>
public sealed class ProjectFile
{
    public int Version { get; set; } = 1;
    public string App { get; set; } = "AUDIOPLAYER";
    public List<Playlist> Playlists { get; set; } = new();
    public string? DownloadFolder { get; set; }
    public bool? Normalize { get; set; }
    public double? TargetLufs { get; set; }
    public bool? AutoMix { get; set; }
    public AutoMixMode? MixMode { get; set; }
    public double? CrossfadeSeconds { get; set; }
    public JamBank? Jam { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, true);
    }

    public static ProjectFile Load(string path)
    {
        var p = JsonSerializer.Deserialize<ProjectFile>(File.ReadAllText(path), Json)
                ?? throw new InvalidDataException("Projeto inválido");
        foreach (var t in p.Playlists.SelectMany(pl => pl.Tracks))
            t.State = File.Exists(t.Path) ? TrackState.Idle : TrackState.Missing;
        return p;
    }
}
