using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Data;
using AudioPlayer.Core;
using AudioPlayer.Models;
using AudioPlayer.Services;
using AudioPlayer.ViewModels;

namespace AudioPlayer.Views;

public partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; }
    private Point _dragStart;
    private const string TrackDragFormat = "AudioPlayer.Tracks";

    public MainWindow()
    {
        InitializeComponent();
        ViewModel = new MainViewModel(Dispatcher);
        DataContext = ViewModel;
        Wave.SeekRequested += s => ViewModel.EditorSeek(s);
        PreviewKeyDown += OnPreviewKeyDown;
        Drop += Window_Drop;
        Closing += OnClosing;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.Settings.ShowTutorialOnStart)
        {
            ViewModel.Settings.ShowTutorialOnStart = false;
            ViewModel.Settings.Save();
            new TutorialWindow { Owner = this }.Show();
        }
        if (ViewModel.Settings.CheckUpdates)
        {
            var up = await UpdateChecker.CheckAsync();
            if (up is { } u && MessageBox.Show(string.Format(Loc.T("UpdateAvailable"), u.version), "AUDIOPLAYER",
                    MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                OpenUrl(u.url);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!ViewModel.ConfirmDiscard()) { e.Cancel = true; return; }
        ViewModel.Dispose();
    }

    // ================= Atalhos =================
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // não roubar teclas enquanto se escreve
        if (Keyboard.FocusedElement is TextBox || IsEditingCell()) return;

        var mod = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool ctrl = mod.HasFlag(ModifierKeys.Control), shift = mod.HasFlag(ModifierKeys.Shift), alt = mod.HasFlag(ModifierKeys.Alt);
        bool handled = true;
        var vm = ViewModel;

        switch (key)
        {
            case Key.Space when !ctrl: vm.PlayPauseCmd.Execute(null); break;
            case Key.Enter when !ctrl: vm.PlaySelectedCmd.Execute(null); break;
            case Key.Escape: vm.StopCmd.Execute(null); break;
            case Key.Right when ctrl: case Key.N when !ctrl: vm.NextCmd.Execute(null); break;
            case Key.Left when ctrl: vm.PrevCmd.Execute(null); break;
            case Key.F when !ctrl: vm.FadeOutCmd.Execute(null); break;
            case Key.A when !ctrl: vm.ToggleAutoMixCmd.Execute(null); break;
            case Key.L when !ctrl: vm.ToggleNormalizeCmd.Execute(null); break;
            case Key.L when ctrl: vm.AnalyzeCmd.Execute(null); break;
            case Key.I when !ctrl: vm.TrimInHereCmd.Execute(null); break;
            case Key.O when !ctrl: vm.TrimOutHereCmd.Execute(null); break;
            case Key.P when !ctrl: vm.PreviewCmd.Execute(null); break;
            case Key.Up when ctrl: vm.MasterVolume += 0.05; break;
            case Key.Down when ctrl: vm.MasterVolume -= 0.05; break;
            case Key.Up when alt: vm.MoveUpCmd.Execute(null); break;
            case Key.Down when alt: vm.MoveDownCmd.Execute(null); break;
            case Key.N when ctrl: vm.NewProjectCmd.Execute(null); break;
            case Key.O when ctrl: vm.OpenProjectCmd.Execute(null); break;
            case Key.S when ctrl && shift: vm.SaveProjectAsCmd.Execute(null); break;
            case Key.S when ctrl: vm.SaveProjectCmd.Execute(null); break;
            case Key.I when ctrl: vm.AddFilesCmd.Execute(null); break;
            case Key.D when ctrl: UrlBox.Focus(); UrlBox.SelectAll(); break;
            case Key.G when ctrl: SetGenre_Click(this, new RoutedEventArgs()); break;
            case Key.Delete: vm.RemoveTracksCmd.Execute(null); break;
            case Key.F1: Tutorial_Click(this, new RoutedEventArgs()); break;
            case Key.T when !ctrl: vm.TapCmd.Execute(null); break;
            case Key.J when ctrl: Jam_Click(this, new RoutedEventArgs()); break;
            case Key.K when ctrl: vm.CreateStackCmd.Execute(null); break;
            case Key.F2: RenamePlaylist_Click(this, new RoutedEventArgs()); break;
            case Key.OemComma when ctrl: Settings_Click(this, new RoutedEventArgs()); break;
            default: handled = false; break;
        }
        e.Handled = handled;
    }

    private bool IsEditingCell()
    {
        var el = Keyboard.FocusedElement as DependencyObject;
        while (el != null)
        {
            if (el is DataGridCell cell) return cell.IsEditing;
            el = el is Visual || el is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(el) : null;
        }
        return false;
    }

    // ================= JAM / detalhes =================
    private JamWindow? _jam;
    private void Jam_Click(object sender, RoutedEventArgs e)
    {
        if (_jam == null || !_jam.IsLoaded)
        {
            _jam = new JamWindow(ViewModel) { Owner = this };
            _jam.Closed += (_, _) => _jam = null;
            _jam.Show();
        }
        else { if (_jam.WindowState == WindowState.Minimized) _jam.WindowState = WindowState.Normal; _jam.Activate(); }
    }

    private string _bpmBefore = "";
    private void BpmBox_GotFocus(object sender, RoutedEventArgs e) => _bpmBefore = BpmBox.Text;
    private void BpmBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // BPM escrito à mão fica bloqueado (a análise já não o substitui)
        System.Windows.Data.BindingOperations.GetBindingExpression(BpmBox, TextBox.TextProperty)?.UpdateSource();
        if (BpmBox.Text != _bpmBefore && ViewModel.SelectedTrack is { } t && t.Bpm is > 0) t.BpmLocked = true;
    }

    // ================= Stacks / cores =================
    private static Stack? StackOf(object sender) => (sender as FrameworkElement)?.Tag as Stack;

    private void StackPlay_Click(object sender, RoutedEventArgs e) { if (StackOf(sender) is { } st) ViewModel.PlayStack(st); }

    private void StackRename_Click(object sender, RoutedEventArgs e)
    {
        if (StackOf(sender) is not { } st) return;
        var dlg = new InputDialog(Loc.T("StackRename"), Loc.T("Name"), st.Name) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.Value)) st.Name = dlg.Value.Trim();
    }

    private void StackDelete_Click(object sender, RoutedEventArgs e) { if (StackOf(sender) is { } st) ViewModel.DeleteStack(st); }

    private void StackColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || StackOf(sender) is not { } st) return;
        var menu = new ContextMenu { PlacementTarget = fe };
        FillColors(menu.Items, MainViewModel.TrackPalette.Where(c => c.Length > 0), c => st.Color = c);
        menu.IsOpen = true;
    }

    private void ColorMenu_Opened(object sender, RoutedEventArgs e)
    {
        ColorMenu.Items.Clear();
        FillColors(ColorMenu.Items, MainViewModel.TrackPalette, c => ViewModel.TrackColorCmd.Execute(c));
    }

    private void MoveToStackMenu_Opened(object sender, RoutedEventArgs e)
    {
        MoveToStackMenu.Items.Clear();
        var pl = ViewModel.SelectedPlaylist;
        if (pl == null || pl.Stacks.Count == 0) { MoveToStackMenu.Items.Add(new MenuItem { Header = "—", IsEnabled = false }); return; }
        foreach (var st in pl.Stacks)
        {
            var mi = new MenuItem { Header = $"{st.ModeIcon}  {st.Name}" };
            mi.Click += (_, _) => MoveSelectionToStack(pl, st, ViewModel.SelectedTracks.ToList());
            MoveToStackMenu.Items.Add(mi);
        }
    }

    /// <summary>Junta faixas a uma stack (vão para o fim dela, para ficarem seguidas).</summary>
    private static void MoveSelectionToStack(Playlist pl, Stack st, List<Track> tracks)
    {
        foreach (var t in tracks.OrderBy(pl.Tracks.IndexOf))
        {
            t.StackId = st.Id;
            var members = pl.Members(st);
            int last = members.Where(m => m != t).Select(pl.Tracks.IndexOf).DefaultIfEmpty(-1).Max();
            int cur = pl.Tracks.IndexOf(t);
            if (last < 0) continue;
            int target = cur > last ? last + 1 : last;
            if (target != cur) pl.Tracks.Move(cur, Math.Clamp(target, 0, pl.Tracks.Count - 1));
        }
    }

    private static void FillColors(ItemCollection items, IEnumerable<string> colors, Action<string> apply)
    {
        foreach (var c in colors)
        {
            var swatch = new System.Windows.Shapes.Rectangle
            {
                Width = 40, Height = 14, Stroke = Brushes.Gray, StrokeThickness = 1,
                Fill = c.Length == 0 ? Brushes.Transparent : new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)),
            };
            var mi = new MenuItem { Header = c.Length == 0 ? Loc.T("NoColor") : (object)swatch };
            mi.Click += (_, _) => apply(c);
            items.Add(mi);
        }
    }

    // ================= Menus =================
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void RecentMenu_Opened(object sender, RoutedEventArgs e)
    {
        RecentMenu.Items.Clear();
        var list = ViewModel.Settings.RecentProjects.Where(File.Exists).ToList();
        if (list.Count == 0) { RecentMenu.Items.Add(new MenuItem { Header = "—", IsEnabled = false }); return; }
        foreach (var p in list)
        {
            var mi = new MenuItem { Header = p };
            mi.Click += (_, _) => ViewModel.OpenProject(p);
            RecentMenu.Items.Add(mi);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var w = new SettingsWindow(ViewModel) { Owner = this };
        w.ShowDialog();
    }

    private void Tutorial_Click(object sender, RoutedEventArgs e) => new TutorialWindow { Owner = this }.Show();

    private void Shortcuts_Click(object sender, RoutedEventArgs e) =>
        new SettingsWindow(ViewModel, "shortcuts") { Owner = this }.ShowDialog();

    private void Companion_Click(object sender, RoutedEventArgs e) =>
        new SettingsWindow(ViewModel, "companion") { Owner = this }.ShowDialog();

    private void About_Click(object sender, RoutedEventArgs e) =>
        new SettingsWindow(ViewModel, "about") { Owner = this }.ShowDialog();

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(Log.FilePath) { UseShellExecute = true }); } catch { }
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void SetGenre_Click(object sender, RoutedEventArgs e)
    {
        var sel = ViewModel.SelectedTracks.ToList();
        if (sel.Count == 0) return;
        var genres = ViewModel.Playlists.SelectMany(p => p.Tracks).Select(t => t.Genre)
            .Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g => g).ToList();
        var dlg = new InputDialog(Loc.T("SetGenre"), string.Format(Loc.T("SetGenrePrompt"), sel.Count), sel[0].Genre, genres, Loc.T("WriteTags")) { Owner = this };
        if (dlg.ShowDialog() == true) ViewModel.SetGenre(sel, dlg.Value, dlg.Option);
    }

    private void RenamePlaylist_Click(object sender, RoutedEventArgs e)
    {
        var pl = ViewModel.SelectedPlaylist;
        if (pl == null) return;
        var dlg = new InputDialog(Loc.T("RenamePlaylist"), Loc.T("Name"), pl.Name) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.Value)) pl.Name = dlg.Value.Trim();
    }

    private void ShowInFolder_Click(object sender, RoutedEventArgs e)
    {
        var t = ViewModel.SelectedTrack;
        if (t != null && File.Exists(t.Path))
            try { Process.Start("explorer.exe", $"/select,\"{t.Path}\""); } catch { }
    }

    private void UrlBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel.DownloadCmd.CanExecute(null)) { ViewModel.DownloadCmd.Execute(null); e.Handled = true; }
    }

    // ================= Grelha =================
    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectedTracks = TrackGrid.SelectedItems.OfType<Track>().ToList();

    private void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: Track t } && !IsEditingCell())
            ViewModel.PlayTrack(t, ViewModel.SelectedPlaylist, ViewModel.Settings.AutoMix);
    }

    private void Grid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(null);

    private void Grid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || IsEditingCell()) return;
        var d = _dragStart - e.GetPosition(null);
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) == null) return;
        var items = TrackGrid.SelectedItems.OfType<Track>().ToList();
        if (items.Count == 0) return;
        DragDrop.DoDragDrop(TrackGrid, new DataObject(TrackDragFormat, items), DragDropEffects.Move | DragDropEffects.Copy);
    }

    private DataGridRow? _dropRow;

    private void Grid_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(TrackDragFormat) ? DragDropEffects.Move
                  : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        var row = FindParent<DataGridRow>(e.OriginalSource as DependencyObject);
        if (row != _dropRow)
        {
            ClearDropMark();
            _dropRow = row;
            if (row != null) { row.BorderBrush = (Brush)FindResource("Accent"); row.BorderThickness = new Thickness(0, 2, 0, 0); }
        }
        e.Handled = true;
    }

    private void Grid_DragLeave(object sender, DragEventArgs e) => ClearDropMark();

    private void ClearDropMark()
    {
        if (_dropRow != null) { _dropRow.BorderThickness = new Thickness(0); _dropRow = null; }
    }

    /// <summary>Largar faixas: insere antes da linha onde se largou e passa a pertencer à stack dessa linha.</summary>
    private void Grid_Drop(object sender, DragEventArgs e)
    {
        ClearDropMark();
        var pl = ViewModel.SelectedPlaylist;
        if (pl == null) return;
        int index = pl.Tracks.Count;
        string? stackId = null;
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: Track over })
        {
            index = pl.Tracks.IndexOf(over);
            stackId = over.StackId;
        }
        else if (FindParent<GroupItem>(e.OriginalSource as DependencyObject) is { DataContext: CollectionViewGroup { Name: TrackGroup { Stack: { } st } } })
        {
            // largado no cabeçalho de uma stack: vai para o fim dela
            var members = pl.Members(st);
            index = members.Count > 0 ? pl.Tracks.IndexOf(members[^1]) + 1 : pl.Tracks.Count;
            stackId = st.Id;
        }

        if (e.Data.GetData(TrackDragFormat) is List<Track> tracks)
        {
            foreach (var t in tracks.OrderBy(pl.Tracks.IndexOf).ToList())
            {
                int cur = pl.Tracks.IndexOf(t);
                if (cur >= 0)
                {
                    int target = Math.Clamp(index > cur ? index - 1 : index, 0, pl.Tracks.Count - 1);
                    if (target != cur) pl.Tracks.Move(cur, target);
                    index = target + 1;
                }
                else pl.Tracks.Insert(Math.Min(index++, pl.Tracks.Count), t);
                t.StackId = stackId;
            }
            ViewModel.SelectedTrack = tracks.FirstOrDefault();
            e.Handled = true;
        }
        else if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            int before = pl.Tracks.Count;
            ViewModel.AddPaths(files, pl, index);
            int added = pl.Tracks.Count - before;
            for (int i = 0; i < added && index + i < pl.Tracks.Count; i++) pl.Tracks[index + i].StackId = stackId;
            e.Handled = true;
        }
    }

    private void PlaylistList_Drop(object sender, DragEventArgs e)
    {
        if (FindParent<ListBoxItem>(e.OriginalSource as DependencyObject) is not { DataContext: Playlist target }) return;
        if (e.Data.GetData(TrackDragFormat) is List<Track> tracks)
        {
            // copiar faixas para outra playlist (Shift = mover)
            var source = ViewModel.SelectedPlaylist;
            foreach (var t in tracks)
            {
                target.Tracks.Add(t);
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && source != null && source != target) source.Tracks.Remove(t);
            }
        }
        else if (e.Data.GetData(DataFormats.FileDrop) is string[] files) ViewModel.AddPaths(files, target);
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Handled) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            var proj = files.FirstOrDefault(f => f.EndsWith(".audioplayer", StringComparison.OrdinalIgnoreCase));
            if (proj != null) ViewModel.OpenProject(proj);
            else ViewModel.AddPaths(files, ViewModel.SelectedPlaylist);
        }
    }

    private static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }
}
