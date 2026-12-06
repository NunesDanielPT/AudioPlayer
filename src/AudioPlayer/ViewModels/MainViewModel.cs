using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using AudioPlayer.Analysis;
using AudioPlayer.Audio;
using AudioPlayer.Core;
using AudioPlayer.Models;
using AudioPlayer.Services;

namespace AudioPlayer.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    public static readonly string[] AudioExtensions = { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".wma", ".aif", ".aiff", ".ogg" };

    private readonly Dispatcher _ui;
    private readonly AudioEngine _engine = new();
    private readonly PreviewPlayer _preview = new();
    private readonly CompanionServer _companion = new();
    private readonly YtDownloader _yt = new();
    private readonly DispatcherTimer _timer;
    private readonly DeviceWatcher _watcher = new();
    private readonly DispatcherTimer _devTimer;
    private readonly SemaphoreSlim _analysisGate = new(1, 1);
    private readonly HashSet<Track> _played = new();
    private CancellationTokenSource? _dlCts;

    private DeckProvider? _active;           // deck no ar
    private Playlist? _activePlaylist;       // playlist de onde saiu a faixa no ar
    private bool _mixTriggered;
    private Track? _previewTrack;

    public AppSettings Settings { get; private set; }
    public ObservableCollection<Playlist> Playlists { get; } = new();
    public List<OutputDeviceInfo> Devices { get; private set; } = new();
    public DeckView DeckA { get; } = new("A");
    public DeckView DeckB { get; } = new("B");

    public MainViewModel(Dispatcher ui)
    {
        _ui = ui;
        Settings = AppSettings.Load();
        Loc.I.Language = Settings.Language;

        Playlists.CollectionChanged += OnPlaylistsChanged;
        NewProjectCore();

        _engine.DeckFinished += d => _ui.InvokeAsync(() => OnDeckFinished(d));
        RestartAudio();

        // Fones / USB / Bluetooth ligados ou desligados, ou mudança da predefinida do Windows:
        // espera um pouco (o Windows manda vários avisos seguidos) e troca a saída sem parar a música.
        _devTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _devTimer.Tick += (_, _) => { _devTimer.Stop(); OnDevicesChanged(); };
        void Kick() => _ui.InvokeAsync(() => { _devTimer.Stop(); _devTimer.Start(); });
        _watcher.Changed += Kick;
        _engine.OutputLost += Kick;
        _watcher.Start();

        _companion.Handler = (cmd, arg) => _ui.Invoke(new Func<string>(() => ExecuteRemote(cmd, arg)));
        _companion.Status = () => _ui.Invoke(new Func<string>(StatusJson));
        if (Settings.CompanionEnabled) _companion.Start(Settings.OscPort, Settings.HttpPort);

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();

        BuildCommands();
    }

    // ================= Propriedades ligadas à UI =================
    private Playlist? _selectedPlaylist;
    public Playlist? SelectedPlaylist
    {
        get => _selectedPlaylist;
        set { if (Set(ref _selectedPlaylist, value)) { OnPropertyChanged(nameof(PlaylistSummary)); OnPropertyChanged(nameof(PlaylistWarning)); } }
    }

    private Track? _selectedTrack;
    public Track? SelectedTrack
    {
        get => _selectedTrack;
        set
        {
            if (!Set(ref _selectedTrack, value)) return;
            if (value != null && value.Peaks == null && value.Exists) value.Peaks = AudioAnalyzer.CachedPeaks(value.Path);
            OnPropertyChanged(nameof(EditorPeaks));
            OnPropertyChanged(nameof(HasSelection));
        }
    }
    public bool HasSelection => SelectedTrack != null;
    public float[]? EditorPeaks => SelectedTrack?.Peaks;

    /// <summary>Faixas selecionadas na grelha (definido pela View).</summary>
    public IList<Track> SelectedTracks { get; set; } = new List<Track>();

    private double _editorPosition = -1;
    /// <summary>Posição do cursor no editor (s) — faixa no ar ou em pré-escuta; -1 = nenhum.</summary>
    public double EditorPosition { get => _editorPosition; set => Set(ref _editorPosition, value); }

    private string? _projectPath;
    public string? ProjectPath { get => _projectPath; private set { if (Set(ref _projectPath, value)) OnPropertyChanged(nameof(WindowTitle)); } }

    private bool _dirty;
    public bool IsDirty { get => _dirty; set { if (Set(ref _dirty, value)) OnPropertyChanged(nameof(WindowTitle)); } }

    public string WindowTitle => $"AUDIOPLAYER — {(ProjectPath != null ? Path.GetFileNameWithoutExtension(ProjectPath) : Loc.T("Untitled"))}{(IsDirty ? " •" : "")}";

    private double _meterL = -90, _meterR = -90, _gr;
    public double MeterL { get => _meterL; set => Set(ref _meterL, value); }
    public double MeterR { get => _meterR; set => Set(ref _meterR, value); }
    public double GainReduction { get => _gr; set => Set(ref _gr, value); }

    private string _status = "";
    public string Status { get => _status; set => Set(ref _status, value); }

    public string OutputName => _engine.OutputName;
    public bool OutputIsDante => Devices.FirstOrDefault(d => d.Kind == Settings.OutputKind && d.Id == Settings.OutputId)?.IsDante == true;
    public bool OutputOk => _engine.OutputOk;

    private Track? _onAir;
    public Track? OnAir { get => _onAir; private set => Set(ref _onAir, value); }
    private Track? _upNext;
    public Track? UpNext { get => _upNext; private set => Set(ref _upNext, value); }

    public bool AutoMix
    {
        get => Settings.AutoMix;
        set { Settings.AutoMix = value; Settings.Save(); OnPropertyChanged(); RefreshUpNext(); Status = value ? Loc.T("AutoMixOn") : Loc.T("AutoMixOff"); }
    }

    public bool Normalize
    {
        get => Settings.Normalize;
        set { Settings.Normalize = value; Settings.Save(); OnPropertyChanged(); ApplyGains(); Status = value ? Loc.T("NormalizeOn") : Loc.T("NormalizeOff"); }
    }

    public double MasterVolume
    {
        get => Settings.MasterVolume;
        set { Settings.MasterVolume = Math.Clamp(value, 0, 1.5); _engine.ApplyMaster(Settings); OnPropertyChanged(); }
    }

    public bool PreviewAvailable => !string.IsNullOrEmpty(Settings.PreviewDeviceId);
    private bool _previewing;
    public bool IsPreviewing { get => _previewing; set => Set(ref _previewing, value); }

    // ---- download ----
    private string _downloadUrl = "";
    public string DownloadUrl { get => _downloadUrl; set => Set(ref _downloadUrl, value); }
    private bool _downloading;
    public bool IsDownloading { get => _downloading; set => Set(ref _downloading, value); }
    private double _dlProgress;
    public double DownloadProgress { get => _dlProgress; set => Set(ref _dlProgress, value); }
    private string _dlStatus = "";
    public string DownloadStatus { get => _dlStatus; set => Set(ref _dlStatus, value); }
    public string DownloadFolder
    {
        get => Settings.DownloadFolder;
        set { Settings.DownloadFolder = value; Settings.Save(); OnPropertyChanged(); IsDirty = true; }
    }

    // ---- resumo de loudness da playlist ----
    public string PlaylistSummary
    {
        get
        {
            var pl = SelectedPlaylist;
            if (pl == null || pl.Tracks.Count == 0) return "";
            var an = pl.Tracks.Where(t => t.Lufs.HasValue && t.Lufs > -70).ToList();
            var total = TimeSpan.FromSeconds(pl.Tracks.Sum(t => t.PlayLength));
            string dur = total.TotalHours >= 1 ? total.ToString(@"h\:mm\:ss") : total.ToString(@"mm\:ss");
            if (an.Count == 0) return string.Format(Loc.T("SummaryNoAnalysis"), pl.Tracks.Count, dur);
            double avg = 10 * Math.Log10(an.Average(t => Math.Pow(10, t.Lufs!.Value / 10)));
            double min = an.Min(t => t.Lufs!.Value), max = an.Max(t => t.Lufs!.Value);
            return string.Format(CultureInfo.CurrentCulture, Loc.T("Summary"), pl.Tracks.Count, dur, avg, min, max, max - min);
        }
    }

    public string PlaylistWarning
    {
        get
        {
            var an = SelectedPlaylist?.Tracks.Where(t => t.Lufs.HasValue && t.Lufs > -70).ToList();
            if (an == null || an.Count < 2) return "";
            double spread = an.Max(t => t.Lufs!.Value) - an.Min(t => t.Lufs!.Value);
            if (spread <= 3) return "";
            return Settings.Normalize
                ? string.Format(CultureInfo.CurrentCulture, Loc.T("WarnSpreadNormOn"), spread)
                : string.Format(CultureInfo.CurrentCulture, Loc.T("WarnSpread"), spread);
        }
    }

    // ================= Comandos =================
    public RelayCommand NewProjectCmd { get; private set; } = null!;
    public RelayCommand OpenProjectCmd { get; private set; } = null!;
    public RelayCommand SaveProjectCmd { get; private set; } = null!;
    public RelayCommand SaveProjectAsCmd { get; private set; } = null!;
    public RelayCommand AddFilesCmd { get; private set; } = null!;
    public RelayCommand AddFolderCmd { get; private set; } = null!;
    public RelayCommand RemoveTracksCmd { get; private set; } = null!;
    public RelayCommand NewPlaylistCmd { get; private set; } = null!;
    public RelayCommand DeletePlaylistCmd { get; private set; } = null!;
    public RelayCommand PlaySelectedCmd { get; private set; } = null!;
    public RelayCommand PlayPauseCmd { get; private set; } = null!;
    public RelayCommand StopCmd { get; private set; } = null!;
    public RelayCommand NextCmd { get; private set; } = null!;
    public RelayCommand PrevCmd { get; private set; } = null!;
    public RelayCommand FadeOutCmd { get; private set; } = null!;
    public RelayCommand AnalyzeCmd { get; private set; } = null!;
    public RelayCommand TrimInHereCmd { get; private set; } = null!;
    public RelayCommand TrimOutHereCmd { get; private set; } = null!;
    public RelayCommand ResetTrimCmd { get; private set; } = null!;
    public RelayCommand AutoTrimCmd { get; private set; } = null!;
    public RelayCommand PreviewCmd { get; private set; } = null!;
    public RelayCommand DownloadCmd { get; private set; } = null!;
    public RelayCommand CancelDownloadCmd { get; private set; } = null!;
    public RelayCommand OpenDownloadFolderCmd { get; private set; } = null!;
    public RelayCommand ChooseDownloadFolderCmd { get; private set; } = null!;
    public RelayCommand ToggleAutoMixCmd { get; private set; } = null!;
    public RelayCommand ToggleNormalizeCmd { get; private set; } = null!;
    public RelayCommand MoveUpCmd { get; private set; } = null!;
    public RelayCommand MoveDownCmd { get; private set; } = null!;

    private void BuildCommands()
    {
        NewProjectCmd = new RelayCommand(() => { if (ConfirmDiscard()) NewProjectCore(); });
        OpenProjectCmd = new RelayCommand(() => OpenProject(null));
        SaveProjectCmd = new RelayCommand(() => SaveProject(false));
        SaveProjectAsCmd = new RelayCommand(() => SaveProject(true));
        AddFilesCmd = new RelayCommand(AddFiles);
        AddFolderCmd = new RelayCommand(AddFolder);
        RemoveTracksCmd = new RelayCommand(RemoveSelected, () => SelectedTrack != null);
        NewPlaylistCmd = new RelayCommand(() => AddPlaylist(null));
        DeletePlaylistCmd = new RelayCommand(DeletePlaylist, () => SelectedPlaylist != null && Playlists.Count > 1);
        PlaySelectedCmd = new RelayCommand(() => { if (SelectedTrack != null) PlayTrack(SelectedTrack, SelectedPlaylist, Settings.AutoMix); });
        PlayPauseCmd = new RelayCommand(PlayPause);
        StopCmd = new RelayCommand(StopAll);
        NextCmd = new RelayCommand(() => Next(true));
        PrevCmd = new RelayCommand(Prev);
        FadeOutCmd = new RelayCommand(() => FadeOut());
        AnalyzeCmd = new RelayCommand(() => QueueAnalysis(SelectedTracks.Count > 0 ? SelectedTracks.ToList() : SelectedPlaylist?.Tracks.ToList() ?? new(), true));
        TrimInHereCmd = new RelayCommand(() => SetTrimHere(true), () => SelectedTrack != null);
        TrimOutHereCmd = new RelayCommand(() => SetTrimHere(false), () => SelectedTrack != null);
        ResetTrimCmd = new RelayCommand(() => { if (SelectedTrack != null) { SelectedTrack.TrimIn = 0; SelectedTrack.TrimOut = 0; } }, () => SelectedTrack != null);
        AutoTrimCmd = new RelayCommand(() => { if (SelectedTrack != null) ApplyAutoTrim(SelectedTrack, true); }, () => SelectedTrack?.MixIn != null);
        PreviewCmd = new RelayCommand(TogglePreview, () => SelectedTrack != null);
        DownloadCmd = new RelayCommand(async () => await DownloadAsync(), () => !IsDownloading && !string.IsNullOrWhiteSpace(DownloadUrl));
        CancelDownloadCmd = new RelayCommand(() => _dlCts?.Cancel(), () => IsDownloading);
        OpenDownloadFolderCmd = new RelayCommand(() => { try { Process.Start("explorer.exe", Settings.DownloadFolder); } catch { } });
        ChooseDownloadFolderCmd = new RelayCommand(ChooseDownloadFolder);
        ToggleAutoMixCmd = new RelayCommand(() => AutoMix = !AutoMix);
        ToggleNormalizeCmd = new RelayCommand(() => Normalize = !Normalize);
        MoveUpCmd = new RelayCommand(() => Move(-1), () => SelectedTrack != null);
        MoveDownCmd = new RelayCommand(() => Move(1), () => SelectedTrack != null);
    }

    // ================= Projeto =================
    private void NewProjectCore()
    {
        foreach (var pl in Playlists) Unhook(pl);
        Playlists.Clear();
        AddPlaylist("Playlist 1");
        ProjectPath = null;
        _played.Clear();
        IsDirty = false;
    }

    public bool ConfirmDiscard()
    {
        if (!IsDirty) return true;
        var r = MessageBox.Show(Loc.T("AskSave"), "AUDIOPLAYER", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) return SaveProject(false);
        return true;
    }

    public void OpenProject(string? path)
    {
        if (!ConfirmDiscard()) return;
        if (path == null)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "AUDIOPLAYER (*.audioplayer)|*.audioplayer|JSON|*.json" };
            if (dlg.ShowDialog() != true) return;
            path = dlg.FileName;
        }
        try
        {
            var p = ProjectFile.Load(path);
            foreach (var pl in Playlists) Unhook(pl);
            Playlists.Clear();
            foreach (var pl in p.Playlists) Playlists.Add(pl);
            if (Playlists.Count == 0) AddPlaylist("Playlist 1");
            if (p.DownloadFolder != null) Settings.DownloadFolder = p.DownloadFolder;
            if (p.Normalize.HasValue) Settings.Normalize = p.Normalize.Value;
            if (p.TargetLufs.HasValue) Settings.TargetLufs = p.TargetLufs.Value;
            if (p.AutoMix.HasValue) Settings.AutoMix = p.AutoMix.Value;
            if (p.MixMode.HasValue) Settings.MixMode = p.MixMode.Value;
            if (p.CrossfadeSeconds.HasValue) Settings.CrossfadeSeconds = p.CrossfadeSeconds.Value;
            Settings.AddRecent(path);
            Settings.Save();
            OnPropertyChanged(nameof(AutoMix)); OnPropertyChanged(nameof(Normalize)); OnPropertyChanged(nameof(DownloadFolder));
            SelectedPlaylist = Playlists[0];
            ProjectPath = path;
            _played.Clear();
            IsDirty = false;
            int missing = Playlists.Sum(pl => pl.Tracks.Count(t => t.State == TrackState.Missing));
            Status = missing > 0 ? string.Format(Loc.T("ProjectMissing"), missing) : Loc.T("ProjectOpened");
            // analisar o que falta
            if (Settings.AutoAnalyze) QueueAnalysis(Playlists.SelectMany(x => x.Tracks).Where(t => !t.Analyzed).ToList(), false);
        }
        catch (Exception ex)
        {
            Log.Error("OpenProject", ex);
            MessageBox.Show(Loc.T("ErrOpen") + "\n" + ex.Message, "AUDIOPLAYER", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public bool SaveProject(bool saveAs)
    {
        var path = ProjectPath;
        if (saveAs || path == null)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "AUDIOPLAYER (*.audioplayer)|*.audioplayer", FileName = "Projeto.audioplayer" };
            if (dlg.ShowDialog() != true) return false;
            path = dlg.FileName;
        }
        try
        {
            var p = new ProjectFile
            {
                Playlists = Playlists.ToList(),
                DownloadFolder = Settings.DownloadFolder,
                Normalize = Settings.Normalize, TargetLufs = Settings.TargetLufs,
                AutoMix = Settings.AutoMix, MixMode = Settings.MixMode, CrossfadeSeconds = Settings.CrossfadeSeconds,
            };
            p.Save(path);
            ProjectPath = path;
            Settings.AddRecent(path); Settings.Save();
            IsDirty = false;
            Status = Loc.T("ProjectSaved");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("SaveProject", ex);
            MessageBox.Show(Loc.T("ErrSave") + "\n" + ex.Message, "AUDIOPLAYER", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    // ================= Playlists / faixas =================
    public Playlist AddPlaylist(string? name)
    {
        var pl = new Playlist { Name = name ?? $"Playlist {Playlists.Count + 1}" };
        Playlists.Add(pl);
        SelectedPlaylist = pl;
        return pl;
    }

    private void DeletePlaylist()
    {
        var pl = SelectedPlaylist;
        if (pl == null || Playlists.Count <= 1) return;
        if (MessageBox.Show(string.Format(Loc.T("AskDeletePlaylist"), pl.Name), "AUDIOPLAYER", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Playlists.Remove(pl);
        SelectedPlaylist = Playlists.FirstOrDefault();
    }

    private void OnPlaylistsChanged(object? s, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null) foreach (Playlist pl in e.NewItems) Hook(pl);
        if (e.OldItems != null) foreach (Playlist pl in e.OldItems) Unhook(pl);
        IsDirty = true;
    }

    private void Hook(Playlist pl)
    {
        pl.PropertyChanged += OnAnyChanged;
        pl.Tracks.CollectionChanged += OnTracksChanged;
        foreach (var t in pl.Tracks) t.PropertyChanged += OnTrackChanged;
    }

    private void Unhook(Playlist pl)
    {
        pl.PropertyChanged -= OnAnyChanged;
        pl.Tracks.CollectionChanged -= OnTracksChanged;
        foreach (var t in pl.Tracks) t.PropertyChanged -= OnTrackChanged;
    }

    private void OnAnyChanged(object? s, PropertyChangedEventArgs e) => IsDirty = true;

    private void OnTracksChanged(object? s, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null) foreach (Track t in e.NewItems) t.PropertyChanged += OnTrackChanged;
        if (e.OldItems != null) foreach (Track t in e.OldItems) t.PropertyChanged -= OnTrackChanged;
        IsDirty = true;
        RefreshSummary();
        RefreshUpNext();
    }

    private void OnTrackChanged(object? s, PropertyChangedEventArgs e)
    {
        if (s is not Track t) return;
        switch (e.PropertyName)
        {
            case nameof(Track.State): case nameof(Track.Analyzing): return;
            case nameof(Track.TrimOut): case nameof(Track.TrimIn):
                foreach (var d in Decks()) if (d.Track == t) d.SetEnd(t.EffectiveOut);
                break;
            case nameof(Track.UserGainDb): case nameof(Track.Lufs):
                ApplyGains(); break;
            case nameof(Track.Genre):
                RefreshUpNext(); break;
        }
        if (e.PropertyName is nameof(Track.Lufs) or nameof(Track.TrimIn) or nameof(Track.TrimOut)) RefreshSummary();
        IsDirty = true;
    }

    private void RefreshSummary() { OnPropertyChanged(nameof(PlaylistSummary)); OnPropertyChanged(nameof(PlaylistWarning)); }

    private void AddFiles()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true,
            Filter = Loc.T("AudioFiles") + "|" + string.Join(";", AudioExtensions.Select(e => "*" + e)) + "|*.*|*.*",
        };
        if (dlg.ShowDialog() == true) AddPaths(dlg.FileNames, SelectedPlaylist);
    }

    private void AddFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog();
        if (dlg.ShowDialog() == true) AddPaths(new[] { dlg.FolderName }, SelectedPlaylist);
    }

    /// <summary>Adiciona ficheiros/pastas (também usado no arrastar-e-largar).</summary>
    public void AddPaths(IEnumerable<string> paths, Playlist? target, int insertAt = -1)
    {
        target ??= SelectedPlaylist ?? AddPlaylist(null);
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
                files.AddRange(Directory.EnumerateFiles(p, "*.*", SearchOption.AllDirectories)
                    .Where(f => AudioExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f));
            else if (File.Exists(p) && AudioExtensions.Contains(Path.GetExtension(p).ToLowerInvariant()))
                files.Add(p);
        }
        var added = new List<Track>();
        foreach (var f in files)
        {
            var t = Track.FromFile(f);
            if (insertAt >= 0 && insertAt <= target.Tracks.Count) target.Tracks.Insert(insertAt++, t);
            else target.Tracks.Add(t);
            added.Add(t);
        }
        Status = string.Format(Loc.T("TracksAdded"), added.Count, target.Name);
        if (Settings.AutoAnalyze && added.Count > 0) QueueAnalysis(added, false);
    }

    private void RemoveSelected()
    {
        var pl = SelectedPlaylist;
        if (pl == null) return;
        var sel = SelectedTracks.Count > 0 ? SelectedTracks.ToList() : SelectedTrack != null ? new List<Track> { SelectedTrack } : new();
        foreach (var t in sel)
        {
            if (Decks().Any(d => d.Track == t && d.IsPlaying)) continue; // não remover o que está no ar
            pl.Tracks.Remove(t);
        }
    }

    private void Move(int dir)
    {
        var pl = SelectedPlaylist; var t = SelectedTrack;
        if (pl == null || t == null) return;
        int i = pl.Tracks.IndexOf(t), j = i + dir;
        if (i < 0 || j < 0 || j >= pl.Tracks.Count) return;
        pl.Tracks.Move(i, j);
        SelectedTrack = t;
    }

    public void SetGenre(IEnumerable<Track> tracks, string genre, bool writeTags)
    {
        foreach (var t in tracks)
        {
            t.Genre = genre.Trim();
            if (writeTags && !Decks().Any(d => d.Track == t)) t.WriteGenreTag();
        }
    }

    private void ChooseDownloadFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = Settings.DownloadFolder };
        if (dlg.ShowDialog() == true) DownloadFolder = dlg.FolderName;
    }

    // ================= Análise =================
    public void QueueAnalysis(List<Track> tracks, bool force)
    {
        var list = tracks.Where(t => (force || !t.Analyzed) && t.Exists && !t.Analyzing).ToList();
        if (list.Count == 0) return;
        foreach (var t in list) t.Analyzing = true;
        _ = Task.Run(async () =>
        {
            await _analysisGate.WaitAsync();
            try
            {
                int i = 0;
                foreach (var t in list)
                {
                    int n = ++i;
                    _ui.InvokeAsync(() => Status = string.Format(Loc.T("Analyzing"), n, list.Count, t.Title));
                    try
                    {
                        var r = AudioAnalyzer.Analyze(t.Path);
                        await _ui.InvokeAsync(() => ApplyAnalysis(t, r));
                    }
                    catch (Exception ex)
                    {
                        Log.Error("Analyze " + t.Path, ex);
                        _ui.InvokeAsync(() => t.Analyzing = false);
                    }
                }
                _ui.InvokeAsync(() => Status = Loc.T("AnalysisDone"));
            }
            finally { _analysisGate.Release(); }
        });
    }

    private void ApplyAnalysis(Track t, AnalysisResult r)
    {
        if (t.Duration <= 0) t.Duration = r.Duration;
        t.Lufs = r.IntegratedLufs;
        t.PeakDb = r.PeakDb;
        t.RmsDb = r.RmsDb;
        t.Bpm = r.Bpm > 0 ? r.Bpm : null;
        t.MixIn = r.FirstAudible;
        t.MixOut = r.MixOut;
        t.EndAudible = r.LastAudible;
        t.Peaks = r.Peaks;
        t.Analyzed = true;
        t.Analyzing = false;
        if (Settings.AutoTrimSilence) ApplyAutoTrim(t, false);
        if (t == SelectedTrack) OnPropertyChanged(nameof(EditorPeaks));
        ApplyGains();
        RefreshSummary();
    }

    private void ApplyAutoTrim(Track t, bool force)
    {
        if (!force && (t.TrimIn > 0 || t.TrimOut > 0)) return; // respeitar trims manuais
        if (t.MixIn is double a && a > 0.15) t.TrimIn = Math.Round(a, 2);
        if (t.EndAudible is double e && e > t.TrimIn + 1 && e < t.Duration - 0.3) t.TrimOut = Math.Round(e, 2);
    }

    private void ApplyGains()
    {
        foreach (var d in Decks())
            if (d.Track != null) d.SetGainDb(d.Track.TotalGainDb(Settings));
    }

    // ================= Leitura =================
    private IEnumerable<DeckProvider> Decks()
    {
        if (_engine.DeckA != null) yield return _engine.DeckA;
        if (_engine.DeckB != null) yield return _engine.DeckB;
    }

    private DeckProvider OtherDeck(DeckProvider? d) => d == _engine.DeckA ? _engine.DeckB : _engine.DeckA;

    /// <summary>Põe uma faixa no ar. Com crossfade se houver algo a tocar.</summary>
    public void PlayTrack(Track t, Playlist? from, bool crossfade)
    {
        if (!t.Exists) { t.State = TrackState.Missing; Status = Loc.T("FileMissing") + " " + t.Path; return; }
        StopPreview();
        var deck = (_active != null && _active.IsPlaying) ? OtherDeck(_active) : (_active ?? _engine.DeckA);
        if (deck.IsPlaying) deck.Stop();
        try { deck.Load(t, t.TotalGainDb(Settings)); }
        catch (Exception ex)
        {
            Log.Error("Load " + t.Path, ex);
            Status = Loc.T("ErrLoad") + " " + ex.Message;
            return;
        }

        double xf = Math.Max(0.05, Settings.CrossfadeSeconds);
        var old = _active;
        if (old != null && old != deck && old.IsPlaying)
        {
            if (crossfade) { old.FadeOut(xf); deck.Play(xf); }
            else { old.Stop(); deck.Play(0); }
            if (old.Track != null) { old.Track.State = TrackState.Played; _played.Add(old.Track); }
        }
        else deck.Play(0);

        _active = deck;
        _activePlaylist = from ?? FindPlaylist(t) ?? SelectedPlaylist;
        _mixTriggered = false;
        foreach (var x in AllTracks()) if (x.State == TrackState.Playing && x != t && !Decks().Any(d => d.Track == x && d.IsPlaying)) x.State = TrackState.Played;
        t.State = TrackState.Playing;
        _played.Add(t);
        OnAir = t;
        RefreshUpNext();
        Status = $"▶ {t.Title}";
    }

    private void PlayPause()
    {
        if (_active != null && _active.IsLoaded)
        {
            if (_active.IsPlaying) { _active.Pause(); Status = Loc.T("Paused"); }
            else { _active.Play(0); Status = $"▶ {_active.Track?.Title}"; }
            return;
        }
        var t = SelectedTrack ?? UpNext ?? SelectedPlaylist?.Tracks.FirstOrDefault();
        if (t != null) PlayTrack(t, SelectedPlaylist, false);
    }

    public void StopAll()
    {
        foreach (var d in Decks())
        {
            if (d.Track != null && d.Track.State == TrackState.Playing) d.Track.State = TrackState.Played;
            d.Stop(); d.Unload();
        }
        _active = null;
        OnAir = null;
        _mixTriggered = false;
        RefreshUpNext();
        Status = Loc.T("Stopped");
    }

    public void FadeOut(double? seconds = null)
    {
        double s = seconds ?? Settings.FadeOutSeconds;
        foreach (var d in Decks()) if (d.IsPlaying) d.FadeOut(s);
        Status = string.Format(Loc.T("FadingOut"), s);
    }

    private void Next(bool manual)
    {
        var n = UpNext ?? ComputeNext();
        if (n == null) { if (manual) Status = Loc.T("EndOfPlaylist"); return; }
        PlayTrack(n, _activePlaylist, manual ? (_active?.IsPlaying == true && Settings.AutoMix) : true);
    }

    private void Prev()
    {
        var pl = _activePlaylist ?? SelectedPlaylist;
        if (pl == null || pl.Tracks.Count == 0) return;
        if (_active?.IsPlaying == true && _active.Track != null && _active.Position - _active.Track.TrimIn > 3)
        { _active.Seek(_active.Track.TrimIn); return; }
        int i = OnAir != null ? pl.Tracks.IndexOf(OnAir) : 0;
        var t = pl.Tracks[Math.Max(0, i - 1)];
        PlayTrack(t, pl, false);
    }

    /// <summary>Escolhe a próxima faixa conforme o modo (ordem, mesmo género, semelhante).</summary>
    private Track? ComputeNext()
    {
        var pl = _activePlaylist ?? SelectedPlaylist;
        if (pl == null || pl.Tracks.Count == 0) return null;
        var cur = OnAir;
        int idx = cur != null ? pl.Tracks.IndexOf(cur) : -1;
        var ordered = Enumerable.Range(1, pl.Tracks.Count).Select(k => pl.Tracks[(idx + k + pl.Tracks.Count) % pl.Tracks.Count])
                                .Where(t => t != cur && t.State != TrackState.Missing).ToList();
        if (idx < 0) ordered = pl.Tracks.Where(t => t.State != TrackState.Missing).ToList();
        if (ordered.Count == 0) return null;

        // Sem automix: segue a ordem da playlist e não volta ao início.
        if (!Settings.AutoMix || Settings.MixMode == AutoMixMode.PlaylistOrder || cur == null)
        {
            if (idx < 0) return ordered.FirstOrDefault();
            return idx + 1 < pl.Tracks.Count ? pl.Tracks.Skip(idx + 1).FirstOrDefault(t => t.State != TrackState.Missing) : (Settings.AutoMix ? ordered.FirstOrDefault() : null);
        }

        var fresh = ordered.Where(t => !_played.Contains(t)).ToList();
        if (fresh.Count == 0) { _played.Clear(); _played.Add(cur); fresh = ordered; }

        if (Settings.MixMode == AutoMixMode.SameGenre && !string.IsNullOrWhiteSpace(cur.Genre))
        {
            var same = fresh.FirstOrDefault(t => GenreMatch(t.Genre, cur.Genre));
            if (same != null) return same;
            return fresh.OrderBy(t => Similarity(cur, t)).First();
        }
        return fresh.OrderBy(t => Similarity(cur, t)).First();
    }

    private static bool GenreMatch(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        a = a.Trim().ToLowerInvariant(); b = b.Trim().ToLowerInvariant();
        return a == b || a.Contains(b) || b.Contains(a);
    }

    /// <summary>Distância entre faixas (menor = mais parecida): género, BPM (meio/dobro), loudness e energia.</summary>
    private static double Similarity(Track a, Track b)
    {
        double d = 0;
        if (GenreMatch(a.Genre, b.Genre)) d -= 3;
        if (a.Bpm is double x && b.Bpm is double y && x > 0 && y > 0)
        {
            double r = Math.Abs(Math.Log2(y / x));
            r = Math.Min(r, Math.Abs(r - 1)); // meio/dobro do andamento também combina
            d += r * 12;
        }
        else d += 1.5;
        if (a.Lufs is double la && b.Lufs is double lb) d += Math.Abs(la - lb) / 3;
        return d;
    }

    private void RefreshUpNext() => UpNext = ComputeNext();

    private Playlist? FindPlaylist(Track t) => Playlists.FirstOrDefault(p => p.Tracks.Contains(t));
    private IEnumerable<Track> AllTracks() => Playlists.SelectMany(p => p.Tracks);

    private void OnDeckFinished(DeckProvider d)
    {
        if (d.Track != null && d.Track.State == TrackState.Playing) { d.Track.State = TrackState.Played; }
        if (d != _active) return; // o deck que saiu num crossfade
        if (Settings.AutoMix || Settings.EndAction == EndAction.Next)
        {
            var n = ComputeNext();
            if (n != null) { PlayTrack(n, _activePlaylist, false); return; }
        }
        OnAir = null;
        RefreshUpNext();
        Status = Loc.T("TrackEnded");
    }

    // ================= Timer =================
    private void Tick()
    {
        try
        {
            UpdateDeck(DeckA, _engine.DeckA);
            UpdateDeck(DeckB, _engine.DeckB);
            if (_engine.Master != null)
            {
                MeterL = Decay(MeterL, ToDb(_engine.Master.PeakL));
                MeterR = Decay(MeterR, ToDb(_engine.Master.PeakR));
                GainReduction = _engine.Master.GainReductionDb;
            }

            // Automix: arranca a mistura no ponto de saída
            if (Settings.AutoMix && !_mixTriggered && _active is { IsPlaying: true, IsFading: false, Track: { } t })
            {
                double xf = Settings.CrossfadeSeconds;
                double outPoint = t.EffectiveOut;
                if (Settings.SmartMixPoints && t.MixOut is double mo && mo > t.TrimIn + xf) outPoint = Math.Min(outPoint, mo);
                double start = Math.Max(t.TrimIn, outPoint - xf);
                if (_active.Position >= start && t.PlayLength > xf * 1.5)
                {
                    _mixTriggered = true;
                    var n = UpNext ?? ComputeNext();
                    if (n != null) PlayTrack(n, _activePlaylist, true);
                }
            }

            // cursor do editor
            if (SelectedTrack != null)
            {
                var d = Decks().FirstOrDefault(x => x.Track == SelectedTrack && x.IsLoaded);
                if (d != null) EditorPosition = d.Position;
                else if (IsPreviewing && _previewTrack == SelectedTrack) EditorPosition = _preview.Position;
                else EditorPosition = -1;
            }
            if (IsPreviewing && !_preview.IsPlaying) IsPreviewing = false;
        }
        catch (Exception ex) { Log.Error("Tick", ex); }
    }

    private void UpdateDeck(DeckView v, DeckProvider? d)
    {
        if (d == null) return;
        var t = d.Track;
        v.Title = t?.Title ?? "—";
        v.Artist = t?.Artist ?? "";
        v.Genre = t?.Genre ?? "";
        v.Bpm = t?.Bpm; v.Lufs = t?.Lufs;
        v.Length = t?.PlayLength ?? 0;
        v.Position = t != null ? Math.Max(0, d.Position - t.TrimIn) : 0;
        v.Remaining = t != null ? d.Remaining : 0;
        v.IsPlaying = d.IsPlaying;
        v.IsFading = d.IsFading && d.IsPlaying;
        v.IsActive = d == _active;
        v.Level = Decay(v.Level, ToDb(d.Level));
    }

    private static double ToDb(float lin) => lin <= 1e-5f ? -90 : 20 * Math.Log10(lin);
    private static double Decay(double prev, double now) => now >= prev ? now : Math.Max(now, prev - 1.2); // ~36 dB/s

    // ================= Trim / pré-escuta =================
    private void SetTrimHere(bool isIn)
    {
        var t = SelectedTrack;
        if (t == null || EditorPosition < 0) { Status = Loc.T("NoPlayhead"); return; }
        if (isIn) t.TrimIn = Math.Round(EditorPosition, 2);
        else t.TrimOut = Math.Round(EditorPosition, 2);
    }

    /// <summary>Clique no editor: procura na faixa no ar ou pré-escuta a partir desse ponto.</summary>
    public void EditorSeek(double seconds)
    {
        var t = SelectedTrack;
        if (t == null) return;
        var d = Decks().FirstOrDefault(x => x.Track == t && x.IsLoaded);
        if (d != null) { d.Seek(seconds); return; }
        if (PreviewAvailable) StartPreview(t, seconds);
    }

    private void TogglePreview()
    {
        if (IsPreviewing) { StopPreview(); return; }
        if (SelectedTrack != null) StartPreview(SelectedTrack, SelectedTrack.TrimIn);
    }

    private void StartPreview(Track t, double from)
    {
        if (!PreviewAvailable) { Status = Loc.T("NoPreviewDevice"); return; }
        if (_preview.Play(Settings.PreviewDeviceId, t.Path, from, t.TotalGainDb(Settings)))
        { _previewTrack = t; IsPreviewing = true; Status = Loc.T("Previewing") + " " + t.Title; }
    }

    private void StopPreview() { _preview.Stop(); IsPreviewing = false; _previewTrack = null; }

    // ================= Download =================
    private async Task DownloadAsync()
    {
        var url = DownloadUrl.Trim();
        if (url.Length == 0) return;
        var target = SelectedPlaylist ?? AddPlaylist(null);
        _dlCts = new CancellationTokenSource();
        IsDownloading = true; DownloadProgress = 0;
        var prog = new Progress<(string msg, double pct)>(p => { DownloadStatus = p.msg; DownloadProgress = p.pct; });
        try
        {
            await _yt.EnsureToolsAsync(prog, _dlCts.Token);
            var files = await _yt.DownloadAsync(url, Settings.DownloadFolder, Settings.DownloadFormat, prog, _dlCts.Token);
            AddPaths(files, target);
            DownloadStatus = string.Format(Loc.T("DlDone"), files.Count, target.Name);
            DownloadUrl = "";
        }
        catch (OperationCanceledException) { DownloadStatus = Loc.T("DlCancelled"); }
        catch (Exception ex)
        {
            Log.Error("Download", ex);
            DownloadStatus = Loc.T("DlError");
            MessageBox.Show(Loc.T("DlError") + "\n\n" + ex.Message + "\n\n" + Loc.T("DlErrorHint"), "AUDIOPLAYER", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { IsDownloading = false; DownloadProgress = 0; }
    }

    public async Task UpdateYtDlpAsync()
    {
        try
        {
            if (!YtDownloader.ToolsReady) { await _yt.EnsureToolsAsync(new Progress<(string, double)>(p => DownloadStatus = p.Item1), CancellationToken.None); }
            var r = await _yt.UpdateYtDlpAsync(CancellationToken.None);
            DownloadStatus = r.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        }
        catch (Exception ex) { DownloadStatus = ex.Message; }
    }

    // ================= Definições / áudio =================
    public void RestartAudio()
    {
        if (Decks().Any(d => d.IsPlaying)) StopAll();
        _engine.StopOutput(); // libertar o driver ASIO antes de o voltar a sondar
        Devices = AudioDevices.Enumerate();
        if (Settings.PreferDante && Settings.OutputKind == OutputKind.Default && string.IsNullOrEmpty(Settings.OutputId))
        {
            var dante = AudioDevices.FindDante(Devices);
            if (dante != null) { Settings.OutputKind = dante.Kind; Settings.OutputId = dante.Id; Settings.Save(); Status = Loc.T("DanteFound") + " " + dante.Name; }
        }
        _engine.Start(Settings, Devices);
        _active = null;
        OnPropertyChanged(nameof(OutputName)); OnPropertyChanged(nameof(OutputIsDante)); OnPropertyChanged(nameof(OutputOk));
        if (!_engine.OutputOk) Status = Loc.T("ErrOutput") + " " + _engine.LastError;
    }

    /// <summary>Reage a mudanças de dispositivos: segue a predefinida, cai para a predefinida se a escolhida desaparecer e volta quando reaparecer.</summary>
    private void OnDevicesChanged()
    {
        try
        {
            Devices = AudioDevices.Enumerate(reprobeAsio: false);
            bool selectedPresent = Settings.OutputKind == OutputKind.Default ||
                                   Devices.Any(d => d.Kind == Settings.OutputKind && d.Id == Settings.OutputId);
            bool reopen;
            if (!_engine.OutputOk) reopen = true;
            else if (Settings.OutputKind == OutputKind.Default)
            {
                var def = AudioEngine.DefaultEndpointId();
                reopen = def != null && def != _engine.CurrentEndpointId;
            }
            else reopen = selectedPresent == _engine.IsFallback; // desapareceu (e ainda não caiu) ou voltou (e está em fallback)

            if (reopen)
            {
                _engine.Reopen(Settings, Devices);
                Status = !_engine.OutputOk ? Loc.T("ErrOutput") + " " + _engine.LastError
                       : _engine.IsFallback ? string.Format(Loc.T("OutputGoneFallback"), _engine.OutputName)
                       : string.Format(Loc.T("OutputSwitched"), _engine.OutputName);
            }

            if (IsPreviewing && !Devices.Any(d => d.Kind == OutputKind.Wasapi && d.Id == Settings.PreviewDeviceId)) StopPreview();
            OnPropertyChanged(nameof(OutputName)); OnPropertyChanged(nameof(OutputIsDante)); OnPropertyChanged(nameof(OutputOk));
        }
        catch (Exception ex) { Log.Error("DevicesChanged", ex); }
    }

    public void ApplySettings(AppSettings s)
    {
        bool audioChanged = s.OutputKind != Settings.OutputKind || s.OutputId != Settings.OutputId ||
                            s.AsioChannelOffset != Settings.AsioChannelOffset || s.SampleRate != Settings.SampleRate || s.LatencyMs != Settings.LatencyMs;
        bool companionChanged = s.CompanionEnabled != Settings.CompanionEnabled || s.OscPort != Settings.OscPort || s.HttpPort != Settings.HttpPort;
        Settings = s;
        Settings.Save();
        Loc.I.Language = s.Language;
        if (audioChanged) RestartAudio();
        _engine.ApplyMaster(Settings);
        if (companionChanged)
        {
            _companion.Stop();
            if (s.CompanionEnabled) _companion.Start(s.OscPort, s.HttpPort);
        }
        ApplyGains();
        foreach (var n in new[] { nameof(AutoMix), nameof(Normalize), nameof(MasterVolume), nameof(DownloadFolder), nameof(PreviewAvailable), nameof(WindowTitle) })
            OnPropertyChanged(n);
        RefreshSummary();
        RefreshUpNext();
    }

    // ================= Companion =================
    private string ExecuteRemote(string cmd, string? arg)
    {
        try
        {
            double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var v);
            bool? flag = arg == null ? null : v != 0 || arg.Equals("true", StringComparison.OrdinalIgnoreCase) || arg.Equals("on", StringComparison.OrdinalIgnoreCase);
            switch (cmd)
            {
                case "play":
                    if (_active is { IsLoaded: true, IsPlaying: false }) _active.Play(0);
                    else if (_active?.IsPlaying != true) PlayPause();
                    break;
                case "pause": _active?.Pause(); break;
                case "toggle": PlayPause(); break;
                case "stop": StopAll(); break;
                case "next": Next(true); break;
                case "prev": Prev(); break;
                case "fade": FadeOut(arg != null && v > 0 ? v : null); break;
                case "automix": AutoMix = flag ?? !AutoMix; break;
                case "normalize": Normalize = flag ?? !Normalize; break;
                case "volume": if (arg != null) MasterVolume = v > 1.5 ? v / 100.0 : v; break;
                case "seek": if (_active?.Track != null) _active.Seek(_active.Track.TrimIn + v); break;
                case "track":
                    {
                        var pl = SelectedPlaylist; int i = (int)v - 1;
                        if (pl != null && i >= 0 && i < pl.Tracks.Count) PlayTrack(pl.Tracks[i], pl, Settings.AutoMix && _active?.IsPlaying == true);
                        break;
                    }
                case "playlist":
                    {
                        int i = (int)v - 1;
                        if (i >= 0 && i < Playlists.Count) SelectedPlaylist = Playlists[i];
                        break;
                    }
                case "status": return StatusJson();
                default: return "{\"ok\":false,\"error\":\"unknown command\"}";
            }
            return "{\"ok\":true}";
        }
        catch (Exception ex) { Log.Error("Remote " + cmd, ex); return "{\"ok\":false}"; }
    }

    private string StatusJson()
    {
        var d = _active;
        var t = d?.Track;
        var o = new
        {
            playing = d?.IsPlaying ?? false,
            title = t?.Title ?? "",
            artist = t?.Artist ?? "",
            genre = t?.Genre ?? "",
            elapsed = t != null && d != null ? Math.Round(d.Position - t.TrimIn, 1) : 0,
            remaining = d != null ? Math.Round(d.Remaining, 1) : 0,
            remainingText = d != null ? DeckView.Fmt(d.Remaining) : "",
            next = UpNext?.Title ?? "",
            automix = Settings.AutoMix,
            normalize = Settings.Normalize,
            volume = Math.Round(Settings.MasterVolume, 2),
            playlist = SelectedPlaylist?.Name ?? "",
            output = _engine.OutputName,
            dante = OutputIsDante,
        };
        return JsonSerializer.Serialize(o);
    }

    public void Dispose()
    {
        _timer.Stop();
        _devTimer.Stop();
        _watcher.Dispose();
        _companion.Dispose();
        _preview.Dispose();
        _engine.Dispose();
    }
}
