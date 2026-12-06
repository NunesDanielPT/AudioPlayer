using AudioPlayer.Core;

namespace AudioPlayer.ViewModels;

public sealed class DeckView : ObservableObject
{
    private string _title = "—", _artist = "", _genre = "";
    private double _position, _length, _remaining, _level;
    private bool _playing, _active, _fading;
    private double? _bpm, _lufs;
    private bool _beatOn, _isNext;
    private int _beatNumber;

    public string Name { get; }
    public DeckView(string name) => Name = name;

    public string Title { get => _title; set => Set(ref _title, value); }
    public string Artist { get => _artist; set => Set(ref _artist, value); }
    public string Genre { get => _genre; set => Set(ref _genre, value); }
    public double Position { get => _position; set { if (Set(ref _position, value)) OnPropertyChanged(nameof(PositionText)); } }
    public double Length { get => _length; set => Set(ref _length, value); }
    public double Remaining { get => _remaining; set { if (Set(ref _remaining, value)) OnPropertyChanged(nameof(RemainingText)); } }
    public double Level { get => _level; set => Set(ref _level, value); }
    public bool IsPlaying { get => _playing; set => Set(ref _playing, value); }
    public bool IsActive { get => _active; set => Set(ref _active, value); }
    public bool IsFading { get => _fading; set => Set(ref _fading, value); }
    /// <summary>Este deck está só a mostrar a próxima faixa (B), sem tocar.</summary>
    public bool IsNext { get => _isNext; set => Set(ref _isNext, value); }
    public double? Bpm { get => _bpm; set { if (Set(ref _bpm, value)) OnPropertyChanged(nameof(BpmText)); } }
    public string BpmText => Bpm is double b && b > 0 ? $"{b:0.#}" : "—";
    /// <summary>Verdadeiro durante o início de cada batida (pisca no deck).</summary>
    public bool BeatOn { get => _beatOn; set => Set(ref _beatOn, value); }
    /// <summary>Tempo dentro do compasso (1–4).</summary>
    public int BeatNumber { get => _beatNumber; set => Set(ref _beatNumber, value); }
    public double? Lufs { get => _lufs; set => Set(ref _lufs, value); }

    public string PositionText => Fmt(Position);
    public string RemainingText => "-" + Fmt(Remaining);

    public static string Fmt(double s)
    {
        if (double.IsNaN(s) || s < 0) s = 0;
        var t = TimeSpan.FromSeconds(s);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss\.f");
    }
}
