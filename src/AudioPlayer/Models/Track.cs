using System.IO;
using System.Text.Json.Serialization;
using AudioPlayer.Core;

namespace AudioPlayer.Models;

public enum TrackState { Idle, Queued, Playing, Played, Missing }

public sealed class Track : ObservableObject
{
    private string _path = "", _title = "", _artist = "", _genre = "", _color = "", _notes = "";
    private string? _stackId;
    private TrackGroup? _group;
    private double _duration, _trimIn, _trimOut, _userGainDb;
    private double? _lufs, _peakDb, _rmsDb, _bpm, _mixOut, _mixIn, _endAudible, _beatOffset;
    private bool _bpmLocked;
    private bool _analyzed, _analyzing;
    private TrackState _state;

    public string Path { get => _path; set => Set(ref _path, value); }
    public string Title { get => _title; set => Set(ref _title, value); }
    public string Artist { get => _artist; set => Set(ref _artist, value); }
    public string Genre { get => _genre; set => Set(ref _genre, value); }
    /// <summary>Cor da faixa na lista ("" = sem cor).</summary>
    public string Color { get => _color; set { if (Set(ref _color, value ?? "")) OnPropertyChanged(nameof(HasColor)); } }
    /// <summary>Notas livres do técnico (deixa, quem entra, observações…).</summary>
    public string Notes { get => _notes; set { if (Set(ref _notes, value ?? "")) OnPropertyChanged(nameof(HasNotes)); } }
    /// <summary>Stack a que pertence (null = solta).</summary>
    public string? StackId { get => _stackId; set => Set(ref _stackId, string.IsNullOrEmpty(value) ? null : value); }
    [JsonIgnore] public TrackGroup? Group { get => _group; set => Set(ref _group, value); }
    [JsonIgnore] public bool HasColor => !string.IsNullOrEmpty(Color);
    [JsonIgnore] public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    /// <summary>Duração total do ficheiro (s).</summary>
    public double Duration { get => _duration; set { if (Set(ref _duration, value)) OnPropertyChanged(nameof(PlayLength)); } }
    /// <summary>Início do trim (s).</summary>
    public double TrimIn { get => _trimIn; set { if (Set(ref _trimIn, Math.Clamp(value, 0, Math.Max(0, Duration)))) OnPropertyChanged(nameof(PlayLength)); } }
    /// <summary>Fim do trim (s). 0 = até ao fim.</summary>
    public double TrimOut { get => _trimOut; set { if (Set(ref _trimOut, Math.Max(0, value))) OnPropertyChanged(nameof(PlayLength)); } }
    /// <summary>Ganho manual extra (dB), somado à normalização.</summary>
    public double UserGainDb { get => _userGainDb; set => Set(ref _userGainDb, Math.Clamp(value, -24, 24)); }

    // Resultados da análise
    public double? Lufs { get => _lufs; set { if (Set(ref _lufs, value)) OnPropertyChanged(nameof(LufsText)); } }
    public double? PeakDb { get => _peakDb; set => Set(ref _peakDb, value); }
    public double? RmsDb { get => _rmsDb; set => Set(ref _rmsDb, value); }
    public double? Bpm { get => _bpm; set { if (Set(ref _bpm, value)) OnPropertyChanged(nameof(BpmText)); } }
    /// <summary>BPM definido à mão (tap / edição) — a análise não o substitui.</summary>
    public bool BpmLocked { get => _bpmLocked; set => Set(ref _bpmLocked, value); }
    /// <summary>Posição (s) da primeira batida detetada — grelha de batidas = BeatOffset + k·60/BPM.</summary>
    public double? BeatOffset { get => _beatOffset; set => Set(ref _beatOffset, value); }
    /// <summary>Ponto sugerido para começar a saída/mistura (s).</summary>
    public double? MixOut { get => _mixOut; set => Set(ref _mixOut, value); }
    /// <summary>Primeiro ponto audível (s).</summary>
    public double? MixIn { get => _mixIn; set => Set(ref _mixIn, value); }
    /// <summary>Último ponto audível (s).</summary>
    public double? EndAudible { get => _endAudible; set => Set(ref _endAudible, value); }
    public bool Analyzed { get => _analyzed; set => Set(ref _analyzed, value); }

    [JsonIgnore] public bool Analyzing { get => _analyzing; set => Set(ref _analyzing, value); }
    [JsonIgnore] public TrackState State { get => _state; set => Set(ref _state, value); }
    [JsonIgnore] public float[]? Peaks { get; set; }
    [JsonIgnore] public string BpmText => Bpm is double b && b > 0 ? $"{b:0.#}" : "—";
    [JsonIgnore] public string LufsText => Lufs is double l ? $"{l:0.0}" : "—";

    /// <summary>Fim efetivo do trim.</summary>
    [JsonIgnore] public double EffectiveOut => TrimOut > 0 && TrimOut <= Duration ? TrimOut : Duration;
    [JsonIgnore] public double PlayLength => Math.Max(0, EffectiveOut - TrimIn);
    [JsonIgnore] public bool Exists => File.Exists(Path);

    /// <summary>Ganho total aplicado (dB) com/sem normalização.</summary>
    public double TotalGainDb(AppSettings s)
    {
        double g = UserGainDb;
        if (s.Normalize && Lufs is double l && l > -70)
        {
            double norm = s.TargetLufs - l;
            if (PeakDb is double p) norm = Math.Min(norm, s.MaxPeakDb - p); // não ultrapassar o pico máximo
            g += Math.Clamp(norm, -24, 18);
        }
        return g;
    }

    public static Track FromFile(string path)
    {
        var t = new Track { Path = path, Title = System.IO.Path.GetFileNameWithoutExtension(path) };
        try
        {
            using var f = TagLib.File.Create(path);
            if (!string.IsNullOrWhiteSpace(f.Tag.Title)) t.Title = f.Tag.Title.Trim();
            t.Artist = (f.Tag.FirstPerformer ?? f.Tag.FirstAlbumArtist ?? "").Trim();
            t.Genre = (f.Tag.FirstGenre ?? "").Trim();
            if (f.Tag.BeatsPerMinute > 0) t.Bpm = f.Tag.BeatsPerMinute;
            t.Duration = f.Properties.Duration.TotalSeconds;
        }
        catch (Exception ex) { Log.Error("Tags " + path, ex); }
        if (t.Duration <= 0)
        {
            try { using var r = new NAudio.Wave.AudioFileReader(path); t.Duration = r.TotalTime.TotalSeconds; }
            catch (Exception ex) { Log.Error("Duration " + path, ex); }
        }
        return t;
    }

    /// <summary>Grava título, artista, género e BPM nas tags do ficheiro.</summary>
    public bool WriteTags()
    {
        try
        {
            using var f = TagLib.File.Create(Path);
            f.Tag.Title = Title;
            f.Tag.Performers = string.IsNullOrWhiteSpace(Artist) ? Array.Empty<string>() : new[] { Artist };
            f.Tag.Genres = string.IsNullOrWhiteSpace(Genre) ? Array.Empty<string>() : new[] { Genre };
            if (Bpm is double b && b > 0) f.Tag.BeatsPerMinute = (uint)Math.Round(b);
            f.Save();
            return true;
        }
        catch (Exception ex) { Log.Error("WriteTags " + Path, ex); return false; }
    }

    public void WriteGenreTag()
    {
        try
        {
            using var f = TagLib.File.Create(Path);
            f.Tag.Genres = string.IsNullOrWhiteSpace(Genre) ? Array.Empty<string>() : new[] { Genre };
            f.Save();
        }
        catch (Exception ex) { Log.Error("WriteGenre " + Path, ex); }
    }
}
