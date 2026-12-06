using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using AudioPlayer.Audio;
using AudioPlayer.Core;
using AudioPlayer.Services;
using AudioPlayer.ViewModels;

namespace AudioPlayer.Views;

public partial class SettingsWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly AppSettings _s;
    private List<OutputDeviceInfo> _devices;

    public SettingsWindow(MainViewModel vm, string? page = null)
    {
        InitializeComponent();
        _vm = vm;
        _s = vm.Settings.Clone();
        _devices = vm.Devices;
        DataContext = _s;

        SelectTag(LangBox, _s.Language);
        SelectTag(RateBox, _s.SampleRate.ToString(CultureInfo.InvariantCulture));
        SelectTag(FormatBox, _s.DownloadFormat);
        FillDevices();
        FillLufs();

        MixModeBox.ItemsSource = new[] { Loc.T("ModeOrder"), Loc.T("ModeGenre"), Loc.T("ModeSimilar") };
        MixModeBox.SelectedIndex = (int)_s.MixMode;
        EndBox.ItemsSource = new[] { Loc.T("EndStop"), Loc.T("EndNext") };
        EndBox.SelectedIndex = (int)_s.EndAction;

        ShortcutList.ItemsSource = Shortcuts();
        CompanionDoc.Text = CompanionText();
        IpText.Text = Loc.T("ThisPcIp") + " " + string.Join("   ", LocalIps());
        VersionText.Text = $"v{UpdateChecker.Current.ToString(3)}";

        Tabs.SelectedItem = page switch
        {
            "shortcuts" => TabShortcuts,
            "companion" => TabCompanion,
            "about" => TabAbout,
            "audio" => TabAudio,
            _ => TabGeneral,
        };
    }

    // ---------- dispositivos ----------
    private void FillDevices()
    {
        OutputBox.ItemsSource = _devices;
        OutputBox.SelectedItem = _devices.FirstOrDefault(d => d.Kind == _s.OutputKind && d.Id == _s.OutputId) ?? _devices.FirstOrDefault();

        var prev = new List<object> { Loc.T("PreviewOff") };
        prev.AddRange(_devices.Where(d => d.Kind == OutputKind.Wasapi));
        PreviewBox.ItemsSource = prev;
        PreviewBox.SelectedItem = _devices.FirstOrDefault(d => d.Kind == OutputKind.Wasapi && d.Id == _s.PreviewDeviceId) ?? prev[0];

        var dante = _devices.Where(d => d.IsDante).ToList();
        DanteText.Text = dante.Count > 0
            ? string.Format(Loc.T("DanteDetected"), string.Join(", ", dante.Select(d => d.Display)))
            : Loc.T("DanteNotDetected");
        DanteInfo.BorderBrush = (System.Windows.Media.Brush)FindResource(dante.Count > 0 ? "Dante" : "Line");
    }

    private void OutputBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var d = OutputBox.SelectedItem as OutputDeviceInfo;
        bool asio = d?.Kind == OutputKind.Asio;
        AsioPanel.Visibility = asio ? Visibility.Visible : Visibility.Collapsed;
        if (!asio || d == null) return;
        var pairs = new List<string>();
        for (int i = 0; i + 1 < d.Channels; i += 2)
        {
            string a = i < d.ChannelNames.Length ? d.ChannelNames[i] : $"Out {i + 1}";
            string b = i + 1 < d.ChannelNames.Length ? d.ChannelNames[i + 1] : $"Out {i + 2}";
            pairs.Add($"{i + 1}-{i + 2}   ({a} / {b})");
        }
        if (pairs.Count == 0) pairs.Add("1-2");
        ChannelBox.ItemsSource = pairs;
        ChannelBox.SelectedIndex = Math.Clamp(_s.AsioChannelOffset / 2, 0, pairs.Count - 1);
    }

    private void Rescan_Click(object sender, RoutedEventArgs e)
    {
        _devices = AudioDevices.Enumerate();
        FillDevices();
    }

    private void FillLufs()
    {
        var presets = new[]
        {
            "-14  (Spotify / YouTube)", "-16  (Apple Music / podcasts)", "-18  (ambiente / background)",
            "-23  (EBU R128 broadcast)", "-24  (ATSC A/85)",
        };
        LufsBox.ItemsSource = presets;
        LufsBox.Text = _s.TargetLufs.ToString("0.#", CultureInfo.InvariantCulture);
    }

    // ---------- guardar ----------
    private bool Collect()
    {
        _s.Language = (LangBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "pt";
        if (int.TryParse((RateBox.SelectedItem as ComboBoxItem)?.Tag as string, out var rate)) _s.SampleRate = rate;
        _s.DownloadFormat = (FormatBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "mp3";

        if (OutputBox.SelectedItem is OutputDeviceInfo d) { _s.OutputKind = d.Kind; _s.OutputId = d.Id; }
        _s.AsioChannelOffset = Math.Max(0, ChannelBox.SelectedIndex) * 2;
        _s.PreviewDeviceId = PreviewBox.SelectedItem is OutputDeviceInfo p ? p.Id : "";

        var lufsText = (LufsBox.Text ?? "").Trim().Split(' ')[0].Replace(',', '.');
        if (double.TryParse(lufsText, NumberStyles.Float, CultureInfo.InvariantCulture, out var l) && l < 0 && l > -40) _s.TargetLufs = l;
        else { MessageBox.Show(Loc.T("ErrLufs"), "AUDIOPLAYER"); Tabs.SelectedItem = TabLoudness; return false; }

        _s.MixMode = (AutoMixMode)Math.Max(0, MixModeBox.SelectedIndex);
        _s.EndAction = (EndAction)Math.Max(0, EndBox.SelectedIndex);
        _s.MaxPeakDb = Math.Clamp(_s.MaxPeakDb, -12, 0);
        _s.OscPort = Math.Clamp(_s.OscPort, 1024, 65535);
        _s.HttpPort = Math.Clamp(_s.HttpPort, 1024, 65535);
        return true;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (!Collect()) return;
        _vm.ApplySettings(_s.Clone());
        _devices = _vm.Devices;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!Collect()) return;
        _vm.ApplySettings(_s.Clone());
        DialogResult = true;
    }

    private void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = _s.DownloadFolder };
        if (dlg.ShowDialog() == true)
        {
            _s.DownloadFolder = dlg.FolderName;
            DataContext = null; DataContext = _s;
        }
    }

    private async void UpdateYtDlp_Click(object sender, RoutedEventArgs e)
    {
        YtStatus.Text = "…";
        await _vm.UpdateYtDlpAsync();
        YtStatus.Text = _vm.DownloadStatus;
    }

    private void OpenTutorial_Click(object sender, RoutedEventArgs e) => new TutorialWindow { Owner = Owner }.Show();

    private void Link_Navigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        MainWindow.OpenUrl(e.Uri.AbsoluteUri);
        e.Handled = true;
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        UpdateText.Text = "…";
        var r = await UpdateChecker.CheckAsync();
        if (r is { } u) { UpdateText.Text = string.Format(Loc.T("UpdateAvailable"), u.version); MainWindow.OpenUrl(u.url); }
        else UpdateText.Text = Loc.T("UpToDate");
    }

    // ---------- helpers ----------
    private static void SelectTag(ComboBox box, string tag)
    {
        foreach (var o in box.Items)
            if (o is ComboBoxItem it && (it.Tag as string) == tag) { box.SelectedItem = it; return; }
        if (box.Items.Count > 0) box.SelectedIndex = 0;
    }

    private static List<Tuple<string, string>> Shortcuts() => new()
    {
        Tuple.Create("Espaço / Space", Loc.T("KsPlayPause")),
        Tuple.Create("Enter", Loc.T("KsPlaySel")),
        Tuple.Create("Esc", Loc.T("KsStop")),
        Tuple.Create("N  ·  Ctrl+→", Loc.T("KsNext")),
        Tuple.Create("Ctrl+←", Loc.T("KsPrev")),
        Tuple.Create("F", Loc.T("KsFade")),
        Tuple.Create("A", Loc.T("KsAutoMix")),
        Tuple.Create("L", Loc.T("KsNormalize")),
        Tuple.Create("I  /  O", Loc.T("KsTrim")),
        Tuple.Create("P", Loc.T("KsPreview")),
        Tuple.Create("T", Loc.T("KsTap")),
        Tuple.Create("Ctrl+K", Loc.T("StackCreate")),
        Tuple.Create("Ctrl+J", Loc.T("KsJam")),
        Tuple.Create("JAM: 1-4 Q-R A-F Z-V", Loc.T("KsJamPads")),
        Tuple.Create("JAM: Numpad 1-9", Loc.T("KsJamNumpad")),
        Tuple.Create("JAM: Tab / Esc", Loc.T("KsJamMode")),
        Tuple.Create("Ctrl+↑ / Ctrl+↓", Loc.T("KsVolume")),
        Tuple.Create("Alt+↑ / Alt+↓", Loc.T("KsMove")),
        Tuple.Create("Del", Loc.T("KsRemove")),
        Tuple.Create("Ctrl+I", Loc.T("KsAdd")),
        Tuple.Create("Ctrl+L", Loc.T("KsAnalyze")),
        Tuple.Create("Ctrl+G", Loc.T("KsGenre")),
        Tuple.Create("Ctrl+D", Loc.T("KsDownload")),
        Tuple.Create("Ctrl+N / O / S", Loc.T("KsProject")),
        Tuple.Create("Ctrl+Shift+S", Loc.T("SaveAs")),
        Tuple.Create("F2", Loc.T("RenamePlaylist")),
        Tuple.Create("Ctrl+,", Loc.T("Settings")),
        Tuple.Create("F1", Loc.T("Tutorial")),
    };

    private string CompanionText()
    {
        var o = _s.OscPort; var h = _s.HttpPort;
        return
$@"OSC  →  UDP {o}   (Companion: módulo ""Generic OSC"")
  /audioplayer/play
  /audioplayer/pause
  /audioplayer/toggle
  /audioplayer/stop
  /audioplayer/next
  /audioplayer/prev
  /audioplayer/fade        [s]      (opcional: segundos)
  /audioplayer/automix     [0|1]    (sem argumento = alternar)
  /audioplayer/normalize   [0|1]
  /audioplayer/volume      [0.0–1.5]
  /audioplayer/track       [n]      (faixa n da playlist selecionada)
  /audioplayer/playlist    [n]
  /audioplayer/seek        [s]
  /audioplayer/stackmode   [0-3]    (stack da faixa no ar: 0 até ao fim, 1 loop, 2 aleatório, 3 uma e para)
  /audioplayer/jam         [n]      (dispara o botão JAM n)
  /audioplayer/jamstop

HTTP →  TCP {h}   (Companion: módulo ""Generic HTTP"")
  GET http://IP:{h}/api/play
  GET http://IP:{h}/api/next
  GET http://IP:{h}/api/fade?value=5
  GET http://IP:{h}/api/automix?value=1
  GET http://IP:{h}/api/volume?value=0.8
  GET http://IP:{h}/api/track/3
  GET http://IP:{h}/api/status     → JSON
      {{ playing, title, artist, genre, elapsed, remaining,
        remainingText, next, bpm, stackMode, automix,
        normalize, volume, playlist, output, dante }}";
    }

    private static IEnumerable<string> LocalIps()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => $"{a.Address} ({n.Name})"))
                .ToList();
        }
        catch { return new[] { IPAddress.Loopback.ToString() }; }
    }
}
