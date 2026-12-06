using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using AudioPlayer.Core;

namespace AudioPlayer.Models;

public enum PadMode { OneShot, Loop, Hold }

/// <summary>Um botão do modo JAM: um excerto (início/fim) de uma faixa.</summary>
public sealed class JamPad : ObservableObject
{
    private string _name = "", _path = "", _color = "", _key = "";
    private double _start, _end, _gainDb, _fadeIn, _fadeOut = 0.05, _duration;
    private PadMode _mode = PadMode.OneShot;
    private bool _playing;
    private double _position, _progress;

    public int Index { get; set; }
    [JsonIgnore] public int Number => Index + 1;
    public string Name { get => _name; set { if (Set(ref _name, value)) OnPropertyChanged(nameof(Label)); } }
    public string Path { get => _path; set { if (Set(ref _path, value)) { OnPropertyChanged(nameof(IsAssigned)); OnPropertyChanged(nameof(Label)); } } }
    public string Color { get => _color; set => Set(ref _color, value); }
    public string Key { get => _key; set => Set(ref _key, value); }
    public double Start { get => _start; set { if (Set(ref _start, Math.Max(0, value))) OnPropertyChanged(nameof(Length)); } }
    public double End { get => _end; set { if (Set(ref _end, Math.Max(0, value))) OnPropertyChanged(nameof(Length)); } }
    /// <summary>Duração total do ficheiro (para o editor).</summary>
    public double Duration { get => _duration; set => Set(ref _duration, value); }
    public double GainDb { get => _gainDb; set => Set(ref _gainDb, Math.Clamp(value, -24, 12)); }
    public double FadeIn { get => _fadeIn; set => Set(ref _fadeIn, Math.Clamp(value, 0, 10)); }
    public double FadeOut { get => _fadeOut; set => Set(ref _fadeOut, Math.Clamp(value, 0, 10)); }
    public PadMode Mode { get => _mode; set => Set(ref _mode, value); }
    public double? Bpm { get; set; }

    [JsonIgnore] public bool IsAssigned => !string.IsNullOrEmpty(Path);
    [JsonIgnore] public double Length => Math.Max(0, (End > Start ? End : Duration) - Start);
    [JsonIgnore] public string Label => IsAssigned ? (string.IsNullOrWhiteSpace(Name) ? System.IO.Path.GetFileNameWithoutExtension(Path) : Name) : "—";

    // estado ao vivo
    [JsonIgnore] public bool IsPlaying { get => _playing; set => Set(ref _playing, value); }
    [JsonIgnore] public double Position { get => _position; set => Set(ref _position, value); }
    private string _remainingText = "";
    [JsonIgnore] public string RemainingText { get => _remainingText; set => Set(ref _remainingText, value); }
    [JsonIgnore] public double Progress { get => _progress; set => Set(ref _progress, value); }
    [JsonIgnore] public float[]? Peaks { get; set; }

    public void Clear()
    {
        Path = ""; Name = ""; Start = End = Duration = 0; GainDb = 0; FadeIn = 0; FadeOut = 0.05; Mode = PadMode.OneShot; Bpm = null; Peaks = null;
    }
}

/// <summary>Banco de botões do modo JAM (guardado no projeto).</summary>
public sealed class JamBank
{
    public const int PadCount = 16;
    public static readonly string[] DefaultKeys = { "1", "2", "3", "4", "Q", "W", "E", "R", "A", "S", "D", "F", "Z", "X", "C", "V" };
    public static readonly string[] Palette =
    {
        "#3DA5F4", "#2ECC71", "#F39C12", "#E74C3C", "#9B59B6", "#1ABC9C", "#E91E63", "#F1C40F",
        "#00BCD4", "#8BC34A", "#FF5722", "#673AB7", "#FF9800", "#03A9F4", "#CDDC39", "#795548",
    };

    /// <summary>Só um excerto de cada vez (disparar um para os outros).</summary>
    public bool Exclusive { get; set; } = true;
    public ObservableCollection<JamPad> Pads { get; set; } = new();

    public static JamBank CreateDefault()
    {
        var b = new JamBank();
        b.Normalize();
        return b;
    }

    /// <summary>Garante 16 botões com índice, tecla e cor.</summary>
    public void Normalize()
    {
        while (Pads.Count < PadCount) Pads.Add(new JamPad());
        while (Pads.Count > PadCount) Pads.RemoveAt(Pads.Count - 1);
        for (int i = 0; i < Pads.Count; i++)
        {
            Pads[i].Index = i;
            if (string.IsNullOrEmpty(Pads[i].Key)) Pads[i].Key = DefaultKeys[i];
            // cores diferentes por botão (bancos antigos ficavam todos azuis)
            if (string.IsNullOrEmpty(Pads[i].Color) || (!Pads[i].IsAssigned && Pads[i].Color == "#3DA5F4" && i > 0))
                Pads[i].Color = Palette[i % Palette.Length];
        }
    }
}
