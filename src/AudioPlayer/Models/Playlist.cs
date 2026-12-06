using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using AudioPlayer.Core;

namespace AudioPlayer.Models;

/// <summary>Como uma stack toca.</summary>
public enum PlayMode { PlayToEnd, LoopSequential, LoopShuffle, SingleTrack }

/// <summary>Stack: um grupo de faixas seguidas dentro da playlist, com o seu modo de reprodução.</summary>
public sealed class Stack : ObservableObject
{
    private string _name = "Stack", _color = "#9B59B6";
    private PlayMode _mode = PlayMode.LoopSequential;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get => _name; set => Set(ref _name, value); }
    public string Color { get => _color; set => Set(ref _color, value); }
    public PlayMode Mode { get => _mode; set { if (Set(ref _mode, value)) OnPropertyChanged(nameof(ModeIcon)); } }
    [System.Text.Json.Serialization.JsonIgnore]
    public string ModeIcon => Mode switch
    {
        PlayMode.LoopSequential => "🔁", PlayMode.LoopShuffle => "🔀", PlayMode.SingleTrack => "①", _ => "⏭",
    };
}

/// <summary>Bloco contíguo da lista: uma stack, ou faixas soltas entre stacks (sem cabeçalho).</summary>
public sealed class TrackGroup
{
    public Stack? Stack { get; init; }
    public int Run { get; init; }
    public bool IsLoose => Stack == null;
    public override string ToString() => Stack?.Name ?? "";
}

/// <summary>Uma playlist (à esquerda); dentro dela podem existir stacks.</summary>
public sealed class Playlist : ObservableObject
{
    private string _name = "Playlist";
    public string Name { get => _name; set => Set(ref _name, value); }
    public ObservableCollection<Track> Tracks { get; set; } = new();
    public ObservableCollection<Stack> Stacks { get; set; } = new();

    public Stack? FindStack(string? id) => id == null ? null : Stacks.FirstOrDefault(s => s.Id == id);

    /// <summary>Faixas de uma stack, pela ordem da lista.</summary>
    public List<Track> Members(Stack st) => Tracks.Where(t => t.StackId == st.Id).ToList();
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
