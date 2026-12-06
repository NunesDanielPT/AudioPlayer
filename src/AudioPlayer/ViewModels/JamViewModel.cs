using System.Collections.ObjectModel;
using AudioPlayer.Analysis;
using AudioPlayer.Audio;
using AudioPlayer.Core;
using AudioPlayer.Models;

namespace AudioPlayer.ViewModels;

public sealed record PadModeOption(PadMode Mode, string Label);

/// <summary>
/// Modo JAM: na edição escolhes uma faixa, cortas o excerto (trim) e atribuis a um botão;
/// na operação disparas os botões (rato ou teclado) com timeline, forma de onda e contagem.
/// </summary>
public sealed class JamViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly Dictionary<JamPad, PadVoice> _voices = new();
    private JamBank _bank = JamBank.CreateDefault();

    public RelayCommand AssignCmd { get; }
    public RelayCommand ClearPadCmd { get; }
    public RelayCommand PreviewCmd { get; }
    public RelayCommand StopAllCmd { get; }
    public RelayCommand EditModeCmd { get; }
    public RelayCommand OperateModeCmd { get; }
    public RelayCommand ColorCmd { get; }
    public RelayCommand RegionFromTrackTrimCmd { get; }
    public RelayCommand SnapToBeatsCmd { get; }

    public JamViewModel(MainViewModel main)
    {
        _main = main;
        AssignCmd = new RelayCommand(p => Assign(p as JamPad ?? SelectedPad), _ => EditorTrack != null && SelectedPad != null);
        ClearPadCmd = new RelayCommand(() => { SelectedPad?.Clear(); _main.IsDirty = true; }, () => SelectedPad?.IsAssigned == true);
        PreviewCmd = new RelayCommand(TogglePreview, () => EditorTrack != null);
        StopAllCmd = new RelayCommand(StopAll);
        EditModeCmd = new RelayCommand(() => IsOperateMode = false);
        OperateModeCmd = new RelayCommand(() => IsOperateMode = true);
        ColorCmd = new RelayCommand(c => { if (SelectedPad != null && c is string s) { SelectedPad.Color = s; _main.IsDirty = true; } });
        RegionFromTrackTrimCmd = new RelayCommand(() => { if (EditorTrack != null) { RegionIn = EditorTrack.TrimIn; RegionOut = EditorTrack.TrimOut; } }, () => EditorTrack != null);
        SnapToBeatsCmd = new RelayCommand(SnapToBeats, () => EditorTrack?.Bpm is > 0);
    }

    // ---------------- banco ----------------
    public JamBank Bank
    {
        get => _bank;
        set
        {
            StopAll();
            _bank = value ?? JamBank.CreateDefault();
            _bank.Normalize();
            foreach (var p in _bank.Pads) if (p.IsAssigned) p.Peaks = AudioAnalyzer.CachedPeaks(p.Path);
            OnPropertyChanged(); OnPropertyChanged(nameof(Pads)); OnPropertyChanged(nameof(Exclusive));
            SelectedPad = _bank.Pads.FirstOrDefault();
        }
    }
    public ObservableCollection<JamPad> Pads => _bank.Pads;
    public bool Exclusive { get => _bank.Exclusive; set { _bank.Exclusive = value; OnPropertyChanged(); _main.IsDirty = true; } }

    public static IReadOnlyList<PadModeOption> ModeOptions => new[]
    {
        new PadModeOption(PadMode.OneShot, Loc.T("PadOneShot")),
        new PadModeOption(PadMode.Loop, Loc.T("PadLoop")),
        new PadModeOption(PadMode.Hold, Loc.T("PadHold")),
    };
    public static IReadOnlyList<string> Palette => JamBank.Palette;

    private bool _operate;
    public bool IsOperateMode { get => _operate; set { if (Set(ref _operate, value)) { OnPropertyChanged(nameof(IsEditMode)); StopPreview(); } } }
    public bool IsEditMode => !_operate;

    // ---------------- biblioteca ----------------
    private string _filter = "";
    public string Filter { get => _filter; set { if (Set(ref _filter, value)) OnPropertyChanged(nameof(Library)); } }

    /// <summary>Todas as faixas das stacks (sem repetidos), filtradas.</summary>
    public List<Track> Library
    {
        get
        {
            var all = _main.Playlists.SelectMany(p => p.Tracks).GroupBy(t => t.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First());
            var f = Filter.Trim();
            if (f.Length > 0)
                all = all.Where(t => t.Title.Contains(f, StringComparison.OrdinalIgnoreCase) || t.Artist.Contains(f, StringComparison.OrdinalIgnoreCase) ||
                                     t.Genre.Contains(f, StringComparison.OrdinalIgnoreCase));
            return all.ToList();
        }
    }
    public void RefreshLibrary() => OnPropertyChanged(nameof(Library));

    // ---------------- editor ----------------
    private Track? _editorTrack;
    public Track? EditorTrack
    {
        get => _editorTrack;
        set
        {
            if (!Set(ref _editorTrack, value)) return;
            StopPreview();
            if (value != null && value.Peaks == null) value.Peaks = AudioAnalyzer.CachedPeaks(value.Path);
            _regionIn = value?.TrimIn ?? 0; _regionOut = value?.TrimOut ?? 0;
            // se o botão selecionado usa esta faixa, mostra o excerto dele
            if (value != null && SelectedPad is { IsAssigned: true } p && SamePath(p.Path, value.Path)) { _regionIn = p.Start; _regionOut = p.End; }
            OnPropertyChanged(nameof(RegionIn)); OnPropertyChanged(nameof(RegionOut)); OnPropertyChanged(nameof(RegionLength));
            OnPropertyChanged(nameof(EditorPeaks)); OnPropertyChanged(nameof(EditorDuration));
        }
    }
    public float[]? EditorPeaks => EditorTrack?.Peaks;
    public double EditorDuration => EditorTrack?.Duration ?? 0;

    private double _regionIn, _regionOut;
    public double RegionIn
    {
        get => _regionIn;
        set { if (Set(ref _regionIn, value)) { SyncPadRegion(); OnPropertyChanged(nameof(RegionLength)); } }
    }
    public double RegionOut
    {
        get => _regionOut;
        set { if (Set(ref _regionOut, value)) { SyncPadRegion(); OnPropertyChanged(nameof(RegionLength)); } }
    }
    public double RegionLength => Math.Max(0, (RegionOut > 0 ? RegionOut : EditorDuration) - RegionIn);

    private double _editorPos = -1;
    public double EditorPosition { get => _editorPos; set => Set(ref _editorPos, value); }

    /// <summary>Editar o excerto atualiza logo o botão selecionado se for da mesma faixa.</summary>
    private void SyncPadRegion()
    {
        if (SelectedPad is { IsAssigned: true } p && EditorTrack != null && SamePath(p.Path, EditorTrack.Path))
        {
            p.Start = RegionIn; p.End = RegionOut; _main.IsDirty = true;
        }
    }

    private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private JamPad? _selectedPad;
    public JamPad? SelectedPad
    {
        get => _selectedPad;
        set
        {
            if (!Set(ref _selectedPad, value)) return;
            OnPropertyChanged(nameof(HasPad));
            if (value is { IsAssigned: true })
            {
                var t = _main.Playlists.SelectMany(p => p.Tracks).FirstOrDefault(x => SamePath(x.Path, value.Path));
                if (t != null)
                {
                    _editorTrack = null; // forçar recarregar
                    EditorTrack = t;
                }
            }
        }
    }
    public bool HasPad => SelectedPad != null;

    private void Assign(JamPad? pad)
    {
        var t = EditorTrack;
        if (pad == null || t == null) return;
        pad.Path = t.Path;
        pad.Name = t.Title;
        pad.Duration = t.Duration;
        pad.Start = RegionIn;
        pad.End = RegionOut;
        pad.Bpm = t.Bpm;
        pad.Peaks = t.Peaks;
        if (string.IsNullOrEmpty(pad.Color)) pad.Color = JamBank.Palette[pad.Index % JamBank.Palette.Length];
        _main.IsDirty = true;
        _main.Status = string.Format(Loc.T("PadAssigned"), t.Title, pad.Index + 1);
    }

    /// <summary>Encosta início e fim do excerto às batidas mais próximas (grelha da análise).</summary>
    private void SnapToBeats()
    {
        var t = EditorTrack;
        if (t?.Bpm is not double bpm || bpm <= 0) return;
        double beat = 60 / bpm, off = t.BeatOffset ?? 0;
        double Snap(double x) => Math.Max(0, off + Math.Round((x - off) / beat) * beat);
        RegionIn = Math.Round(Snap(RegionIn), 3);
        if (RegionOut > 0) RegionOut = Math.Round(Snap(RegionOut), 3);
    }

    // pré-escuta do excerto (saída de pré-escuta se existir; senão pela saída principal)
    private PadVoice? _previewVoice;
    private bool _previewing;
    public bool IsPreviewing { get => _previewing; private set => Set(ref _previewing, value); }

    private void TogglePreview()
    {
        if (IsPreviewing) { StopPreview(); return; }
        var t = EditorTrack;
        if (t == null) return;
        if (_main.PreviewAvailable)
        {
            if (_main.Preview.Play(_main.Settings.PreviewDeviceId, t.Path, RegionIn, 0)) IsPreviewing = true;
        }
        else
        {
            var tmp = new JamPad { Path = t.Path, Start = RegionIn, End = RegionOut, Duration = t.Duration, FadeOut = 0.02 };
            try { _previewVoice = _main.Engine.PlayPad(tmp); IsPreviewing = true; }
            catch (Exception ex) { Log.Error("Jam preview", ex); }
        }
    }

    private void StopPreview()
    {
        if (!IsPreviewing) return;
        _main.Preview.Stop();
        _previewVoice?.Stop();
        _previewVoice = null;
        IsPreviewing = false;
        EditorPosition = -1;
    }

    // ---------------- operação ----------------
    private JamPad? _timelinePad;
    public JamPad? TimelinePad { get => _timelinePad; private set { if (Set(ref _timelinePad, value)) { OnPropertyChanged(nameof(TimelinePeaks)); OnPropertyChanged(nameof(TimelineDuration)); } } }
    public float[]? TimelinePeaks => TimelinePad?.Peaks;
    public double TimelineDuration => TimelinePad?.Duration > 0 ? TimelinePad.Duration : (TimelinePad?.End ?? 0);

    private double _timelinePos = -1;
    public double TimelinePosition { get => _timelinePos; private set => Set(ref _timelinePos, value); }
    private string _countdown = "--:--.-";
    public string Countdown { get => _countdown; private set => Set(ref _countdown, value); }
    private string _elapsed = "";
    public string Elapsed { get => _elapsed; private set => Set(ref _elapsed, value); }
    private bool _endingSoon;
    /// <summary>Faltam menos de 5 s (a contagem fica vermelha).</summary>
    public bool EndingSoon { get => _endingSoon; private set => Set(ref _endingSoon, value); }
    public int PlayingCount => _voices.Count;
    /// <summary>Botões a tocar agora (para a lista na operação).</summary>
    public List<JamPad> PlayingPads { get; private set; } = new();
    private double _meterL = -90, _meterR = -90;
    public double MeterL { get => _meterL; private set => Set(ref _meterL, value); }
    public double MeterR { get => _meterR; private set => Set(ref _meterR, value); }
    public string MeterLText => _meterL <= -60 ? "-∞" : _meterL.ToString("0.0");
    public string MeterRText => _meterR <= -60 ? "-∞" : _meterR.ToString("0.0");

    /// <summary>Carregar no botão (rato ou tecla).</summary>
    public void Press(JamPad pad)
    {
        if (!pad.IsAssigned) return;
        if (_voices.TryGetValue(pad, out var existing) && !existing.IsDone)
        {
            if (pad.Mode != PadMode.Hold) existing.Stop();   // segundo clique para (one-shot / loop)
            return;
        }
        if (Exclusive) foreach (var v in _voices.Values) v.Stop();
        try
        {
            var voice = _main.Engine.PlayPad(pad);
            _voices[pad] = voice;
            if (pad.Peaks == null) pad.Peaks = AudioAnalyzer.CachedPeaks(pad.Path);
            if (pad.Duration <= 0) pad.Duration = _main.Playlists.SelectMany(p => p.Tracks).FirstOrDefault(t => SamePath(t.Path, pad.Path))?.Duration ?? 0;
            TimelinePad = pad;
            pad.IsPlaying = true;
        }
        catch (Exception ex)
        {
            Log.Error("Pad " + pad.Path, ex);
            _main.Status = Loc.T("FileMissing") + " " + pad.Path;
        }
    }

    /// <summary>Largar o botão: só faz efeito no modo "Enquanto pressionado".</summary>
    public void Release(JamPad pad)
    {
        if (pad.Mode == PadMode.Hold && _voices.TryGetValue(pad, out var v)) v.Stop();
    }

    public void StopAll()
    {
        foreach (var v in _voices.Values) v.Stop();
        StopPreview();
    }

    /// <summary>Chamado pelo temporizador principal (~30 fps).</summary>
    public void Tick()
    {
        foreach (var (pad, v) in _voices.ToList())
        {
            if (v.IsDone)
            {
                _voices.Remove(pad);
                v.Dispose();
                pad.IsPlaying = false; pad.Progress = 0; pad.Position = 0; pad.RemainingText = "";
                continue;
            }
            pad.Position = v.Position;
            pad.RemainingText = (pad.Mode == PadMode.Loop ? "↻ " : "-") + DeckView.Fmt(v.Remaining);
            pad.Progress = pad.Length > 0 ? Math.Clamp((v.Position - pad.Start) / pad.Length, 0, 1) : 0;
        }

        var tp = TimelinePad;
        if (tp != null && _voices.TryGetValue(tp, out var tv))
        {
            TimelinePosition = tv.Position;
            double rem = tv.Remaining;
            Countdown = (tp.Mode == PadMode.Loop ? "↻ " : "-") + DeckView.Fmt(rem);
            Elapsed = DeckView.Fmt(tv.Position - tp.Start) + " / " + DeckView.Fmt(tp.Length);
            EndingSoon = tp.Mode != PadMode.Loop && rem < 5;
        }
        else
        {
            TimelinePosition = -1;
            Countdown = tp != null ? DeckView.Fmt(tp.Length) : "--:--.-";
            Elapsed = "";
            EndingSoon = false;
        }
        OnPropertyChanged(nameof(PlayingCount));
        var playing = Pads.Where(p => p.IsPlaying).ToList();
        if (!playing.SequenceEqual(PlayingPads)) { PlayingPads = playing; OnPropertyChanged(nameof(PlayingPads)); }
        MeterL = _main.MeterL; MeterR = _main.MeterR;
        OnPropertyChanged(nameof(MeterLText)); OnPropertyChanged(nameof(MeterRText));

        if (IsPreviewing)
        {
            if (_previewVoice != null)
            {
                if (_previewVoice.IsDone) { _previewVoice.Dispose(); _previewVoice = null; IsPreviewing = false; EditorPosition = -1; }
                else EditorPosition = _previewVoice.Position;
            }
            else
            {
                EditorPosition = _main.Preview.Position;
                double end = RegionOut > 0 ? RegionOut : EditorDuration;
                if (!_main.Preview.IsPlaying || EditorPosition >= end) StopPreview();
            }
        }
    }
}
