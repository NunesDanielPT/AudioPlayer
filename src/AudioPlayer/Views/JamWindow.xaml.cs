using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AudioPlayer.Models;
using AudioPlayer.ViewModels;

namespace AudioPlayer.Views;

public partial class JamWindow : Window
{
    private readonly MainViewModel _main;
    private JamViewModel Vm => _main.Jam;
    private JamPad? _mousePad;
    private Point _dragStart;
    private readonly HashSet<Key> _down = new();

    public JamWindow(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        DataContext = main.Jam;
        Vm.RefreshLibrary();
        if (Vm.SelectedPad == null && Vm.Pads.Count > 0) Vm.SelectedPad = Vm.Pads[0];
        EditWave.SeekRequested += s =>
        {
            // clique na forma de onda: mover o início do excerto para esse ponto
            if (Vm.EditorTrack != null) Vm.RegionIn = Math.Round(s, 2);
        };
        PreviewKeyDown += OnKeyDown;
        PreviewKeyUp += OnKeyUp;
        Closing += (_, _) => Vm.StopAll();
    }

    // ---------------- botões ----------------
    private static JamPad? PadOf(object sender) => (sender as FrameworkElement)?.Tag as JamPad;

    private void Pad_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var pad = PadOf(sender);
        if (pad == null) return;
        if (Vm.IsOperateMode)
        {
            _mousePad = pad;
            Vm.Press(pad);
            e.Handled = true;
        }
        else Vm.SelectedPad = pad;
    }

    private void Pad_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Vm.IsOperateMode && _mousePad != null) { Vm.Release(_mousePad); _mousePad = null; }
    }

    private void Pad_MouseLeave(object sender, MouseEventArgs e)
    {
        // modo "enquanto pressionado": sair do botão com o rato carregado também solta
        if (Vm.IsOperateMode && _mousePad != null && PadOf(sender) == _mousePad) { Vm.Release(_mousePad); _mousePad = null; }
    }

    // ---------------- arrastar faixa → botão ----------------
    private void Lib_MouseDown(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(null);

    private void Lib_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var d = _dragStart - e.GetPosition(null);
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        if (LibList.SelectedItem is Track t) DragDrop.DoDragDrop(LibList, new DataObject(typeof(Track), t), DragDropEffects.Copy);
    }

    private void PadGrid_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(Track)) is not Track t) return;
        var el = e.OriginalSource as DependencyObject;
        while (el != null && !(el is FrameworkElement { Tag: JamPad })) el = el is Visual ? VisualTreeHelper.GetParent(el) : null;
        if ((el as FrameworkElement)?.Tag is not JamPad pad) return;
        Vm.SelectedPad = pad;
        if (Vm.EditorTrack != t) Vm.EditorTrack = t;
        Vm.AssignCmd.Execute(pad);
    }

    // ---------------- teclado ----------------
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab) { Vm.IsOperateMode = !Vm.IsOperateMode; e.Handled = true; return; }
        if (Keyboard.FocusedElement is TextBox) return;
        if (key == Key.Escape || (key == Key.Space && Vm.IsOperateMode)) { Vm.StopAll(); e.Handled = true; return; }

        if (Vm.IsOperateMode)
        {
            if (!_down.Add(key)) { e.Handled = true; return; } // ignora auto-repetição
            var pad = PadForKey(key);
            if (pad != null) { Vm.Press(pad); e.Handled = true; }
        }
        else if (key == Key.P) { Vm.PreviewCmd.Execute(null); e.Handled = true; }
        else if (key == Key.Enter && Vm.AssignCmd.CanExecute(null)) { Vm.AssignCmd.Execute(null); e.Handled = true; }
    }

    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        _down.Remove(key);
        if (!Vm.IsOperateMode || Keyboard.FocusedElement is TextBox) return;
        var pad = PadForKey(key);
        if (pad != null) { Vm.Release(pad); e.Handled = true; }
    }

    private JamPad? PadForKey(Key key)
    {
        // Numpad 1–9 dispara sempre os botões 1–9 (e Numpad 0 o 10), seja qual for a tecla configurada
        if (key >= Key.NumPad1 && key <= Key.NumPad9) { int n = key - Key.NumPad1; return n < Vm.Pads.Count ? Vm.Pads[n] : null; }
        if (key == Key.NumPad0) return Vm.Pads.Count > 9 ? Vm.Pads[9] : null;
        string? ch = key switch
        {
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            >= Key.A and <= Key.Z => ((char)('A' + (key - Key.A))).ToString(),
            _ => null,
        };
        if (ch == null) return null;
        return Vm.Pads.FirstOrDefault(p => string.Equals(p.Key, ch, StringComparison.OrdinalIgnoreCase));
    }
}
