using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AudioPlayer.Controls;

/// <summary>
/// Forma de onda com marcadores de trim arrastáveis (entrada/saída), ponto de mistura e cursor.
/// Clique simples = procurar/pré-escutar; arrastar as linhas verdes/vermelhas = trim.
/// </summary>
public sealed class WaveformView : FrameworkElement
{
    public static readonly DependencyProperty PeaksProperty = Reg(nameof(Peaks), typeof(float[]), null);
    public static readonly DependencyProperty DurationProperty = Reg(nameof(Duration), typeof(double), 0.0);
    public static readonly DependencyProperty PositionProperty = Reg(nameof(Position), typeof(double), -1.0);
    public static readonly DependencyProperty MixOutProperty = Reg(nameof(MixOut), typeof(double?), null);
    public static readonly DependencyProperty TrimInProperty = DependencyProperty.Register(nameof(TrimIn), typeof(double), typeof(WaveformView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty TrimOutProperty = DependencyProperty.Register(nameof(TrimOut), typeof(double), typeof(WaveformView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    private static DependencyProperty Reg(string n, Type t, object? d) =>
        DependencyProperty.Register(n, t, typeof(WaveformView), new FrameworkPropertyMetadata(d, FrameworkPropertyMetadataOptions.AffectsRender));

    public float[]? Peaks { get => (float[]?)GetValue(PeaksProperty); set => SetValue(PeaksProperty, value); }
    public double Duration { get => (double)GetValue(DurationProperty); set => SetValue(DurationProperty, value); }
    public double Position { get => (double)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    public double? MixOut { get => (double?)GetValue(MixOutProperty); set => SetValue(MixOutProperty, value); }
    public double TrimIn { get => (double)GetValue(TrimInProperty); set => SetValue(TrimInProperty, value); }
    public double TrimOut { get => (double)GetValue(TrimOutProperty); set => SetValue(TrimOutProperty, value); }

    /// <summary>Clique para procurar (segundos).</summary>
    public event Action<double>? SeekRequested;

    private enum Drag { None, In, Out }
    private Drag _drag;

    private static readonly Brush Bg = Freeze(new SolidColorBrush(Color.FromRgb(0x12, 0x14, 0x18)));
    private static readonly Brush Wave = Freeze(new SolidColorBrush(Color.FromRgb(0x3D, 0xA5, 0xF4)));
    private static readonly Brush WaveOff = Freeze(new SolidColorBrush(Color.FromRgb(0x2A, 0x3A, 0x48)));
    private static readonly Brush Shade = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)));
    private static readonly Pen InPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x2E, 0xCC, 0x71)), 2));
    private static readonly Pen OutPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xE7, 0x4C, 0x3C)), 2));
    private static readonly Pen MixPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xF3, 0x9C, 0x12)), 1) { DashStyle = DashStyles.Dash });
    private static readonly Pen Head = Freeze(new Pen(Brushes.White, 1.5));
    private static readonly Pen Grid = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), 1));

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public WaveformView()
    {
        Focusable = false;
        ClipToBounds = true;
        Cursor = Cursors.IBeam;
    }

    private double EffOut => TrimOut > 0 && TrimOut <= Duration ? TrimOut : Duration;
    private double X(double sec) => Duration <= 0 ? 0 : sec / Duration * ActualWidth;
    private double Sec(double x) => Duration <= 0 ? 0 : Math.Clamp(x / Math.Max(1, ActualWidth) * Duration, 0, Duration);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, mid = h / 2;
        dc.DrawRectangle(Bg, null, new Rect(0, 0, w, h));
        if (w < 2 || h < 2) return;

        var peaks = Peaks;
        if (peaks != null && peaks.Length > 0 && Duration > 0)
        {
            double xIn = X(TrimIn), xOut = X(EffOut);
            var on = new StreamGeometry(); var off = new StreamGeometry();
            using (var gOn = on.Open())
            using (var gOff = off.Open())
            {
                int cols = (int)w;
                for (int x = 0; x < cols; x++)
                {
                    int a = (int)((long)x * peaks.Length / cols), b = (int)((long)(x + 1) * peaks.Length / cols);
                    float p = 0;
                    for (int i = a; i < Math.Max(a + 1, b) && i < peaks.Length; i++) if (peaks[i] > p) p = peaks[i];
                    double hh = Math.Max(0.5, Math.Min(1, p) * (mid - 2));
                    var g = x >= xIn && x <= xOut ? gOn : gOff;
                    g.BeginFigure(new Point(x + 0.5, mid - hh), false, false);
                    g.LineTo(new Point(x + 0.5, mid + hh), true, false);
                }
            }
            on.Freeze(); off.Freeze();
            dc.DrawGeometry(null, new Pen(Wave, 1), on);
            dc.DrawGeometry(null, new Pen(WaveOff, 1), off);

            // áreas fora do trim
            dc.DrawRectangle(Shade, null, new Rect(0, 0, Math.Max(0, xIn), h));
            dc.DrawRectangle(Shade, null, new Rect(xOut, 0, Math.Max(0, w - xOut), h));

            // grelha de tempo a cada 30 s
            for (double t = 30; t < Duration; t += 30) dc.DrawLine(Grid, new Point(X(t), h - 6), new Point(X(t), h));

            if (MixOut is double mo && mo > 0 && mo < Duration)
                dc.DrawLine(MixPen, new Point(X(mo), 0), new Point(X(mo), h));

            dc.DrawLine(InPen, new Point(xIn, 0), new Point(xIn, h));
            dc.DrawLine(OutPen, new Point(xOut, 0), new Point(xOut, h));
            DrawLabel(dc, Fmt(TrimIn), xIn + 3, 2, InPen.Brush);
            DrawLabel(dc, Fmt(EffOut), Math.Max(0, xOut - 46), 2, OutPen.Brush);

            if (Position >= 0) dc.DrawLine(Head, new Point(X(Position), 0), new Point(X(Position), h));
        }
        else
        {
            DrawLabel(dc, Core.Loc.T("NoWaveform"), 8, mid - 8, Brushes.Gray);
        }
    }

    private void DrawLabel(DrawingContext dc, string text, double x, double y, Brush b)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(ft, new Point(x, y));
    }

    private static string Fmt(double s) => TimeSpan.FromSeconds(Math.Max(0, s)).ToString(@"m\:ss\.f");

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Duration <= 0) return;
        double x = e.GetPosition(this).X;
        if (_drag == Drag.In) TrimIn = Math.Round(Math.Min(Sec(x), EffOut - 0.5), 2);
        else if (_drag == Drag.Out) { var s = Math.Round(Math.Max(Sec(x), TrimIn + 0.5), 2); TrimOut = s >= Duration - 0.05 ? 0 : s; }
        else Cursor = Math.Abs(x - X(TrimIn)) < 6 || Math.Abs(x - X(EffOut)) < 6 ? Cursors.SizeWE : Cursors.IBeam;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Duration <= 0) return;
        double x = e.GetPosition(this).X;
        if (Math.Abs(x - X(TrimIn)) < 6) _drag = Drag.In;
        else if (Math.Abs(x - X(EffOut)) < 6) _drag = Drag.Out;
        else { SeekRequested?.Invoke(Sec(x)); return; }
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _drag = Drag.None;
        ReleaseMouseCapture();
    }
}

/// <summary>Medidor de nível vertical (dBFS), -60 a 0.</summary>
public sealed class LevelMeter : FrameworkElement
{
    public static readonly DependencyProperty DbProperty = DependencyProperty.Register(nameof(Db), typeof(double), typeof(LevelMeter),
        new FrameworkPropertyMetadata(-90.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Db { get => (double)GetValue(DbProperty); set => SetValue(DbProperty, value); }

    private static readonly Brush G = Fz(new SolidColorBrush(Color.FromRgb(0x2E, 0xCC, 0x71)));
    private static readonly Brush Y = Fz(new SolidColorBrush(Color.FromRgb(0xF1, 0xC4, 0x0F)));
    private static readonly Brush R = Fz(new SolidColorBrush(Color.FromRgb(0xE7, 0x4C, 0x3C)));
    private static readonly Brush Bg = Fz(new SolidColorBrush(Color.FromRgb(0x1A, 0x1D, 0x22)));
    private static Brush Fz(SolidColorBrush b) { b.Freeze(); return b; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Bg, null, new Rect(0, 0, w, h));
        double frac = Math.Clamp((Db + 60) / 60, 0, 1);
        double top = h * (1 - frac);
        double y18 = h * (1 - (60 - 18) / 60.0), y6 = h * (1 - (60 - 6) / 60.0);
        if (top < h) dc.DrawRectangle(G, null, new Rect(0, Math.Max(top, y18), w, h - Math.Max(top, y18)));
        if (top < y18) dc.DrawRectangle(Y, null, new Rect(0, Math.Max(top, y6), w, y18 - Math.Max(top, y6)));
        if (top < y6) dc.DrawRectangle(R, null, new Rect(0, top, w, y6 - top));
    }
}
