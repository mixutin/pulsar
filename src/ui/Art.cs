using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Pulsar {
  static class Paint {
    public static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);
    public static SolidColorBrush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static readonly FontFamily head = new FontFamily("Bahnschrift, Segoe UI"); public static readonly Typeface Face = new Typeface(head, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    public static FormattedText Text(string s, double size, Brush b, double dpi) => new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, b, dpi);

    /// <summary>The logo: a small star, its two beams, and the loops of its field. In a 64 by 64 box.</summary>
    public static Drawing Logo() {
      var g = new DrawingGroup(); using (var c = g.Open()) {
        c.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 64, 64)); c.PushTransform(new RotateTransform(32, 32, 32)); var mint = Hex("#7DF9D0");
        foreach (int s in new[] { -1, 1 }) { var beam = new StreamGeometry(); using (var x = beam.Open()) { x.BeginFigure(new Point(32, 32), true, true); x.LineTo(new Point(23, 32 + s * 31), false, false); x.QuadraticBezierTo(new Point(32, 32 + s * 34), new Point(41, 32 + s * 31), false, false); } var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(32, 32), EndPoint = new Point(32, 32 + s * 32) }; b.GradientStops.Add(new GradientStop(Hex("#F4FFFB"), 0)); b.GradientStops.Add(new GradientStop(mint, .45)); b.GradientStops.Add(new GradientStop(Hex("#1C8F78"), 1)); c.DrawGeometry(b, null, beam); }
        var pen = new Pen(Brush(Hex("#FF7A66")), 3.4); c.DrawEllipse(null, pen, new Point(18.5, 32), 11, 13); c.DrawEllipse(null, pen, new Point(45.5, 32), 11, 13); c.DrawEllipse(Brush(Hex("#04070B")), null, new Point(32, 32), 10.5, 10.5); c.DrawEllipse(Brush(Hex("#F4FFFB")), null, new Point(32, 32), 7.6, 7.6); c.Pop();
      }
      g.Freeze(); return g;
    }
  }

  /// <summary>
  /// The cover of a game without a picture: its own signal, drawn as stacked pulses the way pulsars are plotted. Every game gets different ones, always the same for the same game.
  /// </summary>
  class SignalCover : FrameworkElement {
    const int Rows = 17, Steps = 44; readonly double[,] h = new double[Rows, Steps + 1], phase = new double[Rows, 2]; readonly string title, console; readonly Color color; double beat = -1;
    public SignalCover(Game g) {
      title = g.title ?? ""; console = g.Console?.Short ?? "?"; color = Paint.Hex(g.Console?.Color ?? "#8AA0A6"); uint s = 2166136261; foreach (char c in g.system + "|" + (g.full ?? g.title)) s = (s ^ c) * 16777619; var r = new Random((int)s); double mid = .5 + (r.NextDouble() - .5) * .16, wide = .10 + r.NextDouble() * .06; int peaks = 2 + r.Next(3); var at = Enumerable.Range(0, peaks).Select(_ => mid + (r.NextDouble() - .5) * .34).ToArray();
      for (int y = 0; y < Rows; y++) { phase[y, 0] = r.NextDouble() * 6.28; phase[y, 1] = 1.5 + r.NextDouble() * 2; var amp = at.Select(_ => .25 + r.NextDouble() * .95).ToArray(); double env = Math.Sin((y + 1.5) / (Rows + 1) * Math.PI); for (int x = 0; x <= Steps; x++) { double u = x / (double)Steps, v = r.NextDouble() * .05; for (int k = 0; k < peaks; k++) { double d = (u - at[k] - Math.Sin(y * .7 + k) * .02) / (wide * .5); v += amp[k] * Math.Exp(-d * d); } h[y, x] = v * (.45 + .55 * env); } }
      ClipToBounds = true;
    }
    /// <summary>Lets the pulses beat while the game is picked. A negative time stands still.</summary>
    public void Beat(double t) { beat = t; InvalidateVisual(); }
    protected override void OnRender(DrawingContext c) {
      double w = ActualWidth, t = ActualHeight; if (w < 8 || t < 8) return; var night = Paint.Hex("#070D12"); var back = new LinearGradientBrush(Paint.Mix(night, color, .30), Paint.Mix(night, color, .05), 90); back.Freeze(); c.DrawRectangle(back, null, new Rect(0, 0, w, t));
      double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip, top = t * .47, step = t * .40 / Rows, high = t * .115;
      for (int y = 0; y < Rows; y++) {
        double k = beat < 0 ? 1 : 1 + .45 * Math.Sin(beat * phase[y, 1] + phase[y, 0]), line = top + step * y; var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(new Point(w * .10, line), true, false); for (int i = 0; i <= Steps; i++) x.LineTo(new Point(w * (.10 + .80 * i / Steps), line - h[y, i] * high * k), true, true); } g.Freeze();
        c.DrawGeometry(Paint.Brush(Paint.Mix(night, color, .30 - .25 * line / t)), new Pen(Paint.Brush(Paint.Mix(color, Colors.White, .25 + .35 * (1 - y / (double)Rows))), Math.Max(1, w / 150)), g);
      }
      double size = Math.Max(11, w * .118); FormattedText f; do { f = Paint.Text(title, size, Brushes.White, dpi); f.MaxTextWidth = w * .82; f.LineHeight = size * 1.08; if (f.Height <= t * .27) break; size *= .92; } while (size > 9); f.MaxTextHeight = t * .29; f.Trimming = TextTrimming.WordEllipsis; c.DrawText(f, new Point(w * .09, w * .09));
      c.DrawText(Paint.Text(console, Math.Max(9, w * .075), Paint.Brush(Paint.Mix(color, Colors.White, .35)), dpi), new Point(w * .09, t - w * .16));
    }
  }

  /// <summary>Loads pictures off the screen's thread and keeps the last few hundred.</summary>
  static class Pictures {
    static readonly Dictionary<string, BitmapSource> kept = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase); static readonly Queue<string> order = new Queue<string>();
    public static async void Into(Image i, string file, int wide, Action failed) {
      string key = wide + "|" + file; if (kept.TryGetValue(key, out var b)) { i.Source = b; return; }
      b = await Task.Run(() => { try { var x = new BitmapImage(); using (var s = File.OpenRead(file)) { x.BeginInit(); x.CacheOption = BitmapCacheOption.OnLoad; x.DecodePixelWidth = wide; x.StreamSource = s; x.EndInit(); } x.Freeze(); return x; } catch (Exception e) when (!(e is OutOfMemoryException)) { return null; } }); // damaged pictures throw all kinds of things
      if (b == null) { failed(); return; } if (!kept.ContainsKey(key)) { kept[key] = b; order.Enqueue(key); if (order.Count > 400) kept.Remove(order.Dequeue()); } i.Source = b;
    }
  }

  /// <summary>One game in a row or grid: its cover, title and console.</summary>
  class Tile : Button {
    public Game Game; readonly Border frame = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent }; readonly TextBlock name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 9, 0, 0) }, sub = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12.5, Margin = new Thickness(2, 1, 0, 0) }; readonly Grid pic = new Grid(); SignalCover signal; readonly Action<double> beat;
    static readonly Brush mint = Paint.Brush(Paint.Hex("#7DF9D0")), soft = Paint.Brush(Paint.Hex("#9DB4B6")), warm = Paint.Brush(Paint.Hex("#FF7A66"));
    public Tile(Style style) {
      Style = style; sub.Foreground = soft; frame.Child = pic; var d = new DockPanel(); DockPanel.SetDock(sub, Dock.Bottom); DockPanel.SetDock(name, Dock.Bottom); d.Children.Add(sub); d.Children.Add(name); d.Children.Add(frame); Content = d; beat = t => signal?.Beat(t);
      GotKeyboardFocus += (s, e) => Lit(true); LostKeyboardFocus += (s, e) => Lit(IsMouseOver); MouseEnter += (s, e) => Lit(true); MouseLeave += (s, e) => Lit(IsKeyboardFocused); Unloaded += (s, e) => Space.Stop(beat);
    }
    void Lit(bool yes) { frame.BorderBrush = yes ? mint : Brushes.Transparent; Space.Scale(frame, yes ? 1.035 : 1); Panel.SetZIndex(this, yes ? 1 : 0); Space.Stop(beat); if (yes && signal != null && Space.Moving) Space.Each(beat); else signal?.Beat(-1); }
    public void Show(Game g, string picture) {
      Game = g; name.Text = g.title; sub.Inlines.Clear(); if (g.favourite) sub.Inlines.Add(new System.Windows.Documents.Run("♥ ") { Foreground = warm }); sub.Inlines.Add(new System.Windows.Documents.Run(g.missing ? "File is missing" : g.Console?.Name ?? "Which console?")); Opacity = g.missing ? .5 : 1; AutomationProperties.SetName(this, g.title + ", " + (g.Console?.Name ?? "unknown console")); ToolTip = null;
      Space.Stop(beat); pic.Children.Clear(); signal = null; Fill(pic, g, picture, 360, s => signal = s); if (IsKeyboardFocused || IsMouseOver) Lit(true);
    }
    public static void Fill(Grid into, Game g, string picture, int wide, Action<SignalCover> drawn = null) {
      into.Children.Clear(); void draw() { var s = new SignalCover(g); into.Children.Clear(); into.Children.Add(s); drawn?.Invoke(s); } if (picture == null) { draw(); return; }
      // Icons from the console are small, so they sit on a drawn cover instead of being blown up.
      if (Newer.IsIcon(picture)) { draw(); var art = new Image { Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(art, BitmapScalingMode.HighQuality); var on = new Border { Child = art, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false }; into.Children.Add(on); on.Loaded += (o, e) => { double w = into.ActualWidth, h = into.ActualHeight; art.MaxWidth = w * .66; art.MaxHeight = w * .44; on.Margin = new Thickness(0, h * .26, 0, 0); }; Pictures.Into(art, picture, 256, () => into.Children.Remove(on)); return; }
      var i = new Image { Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); into.Children.Add(new Rectangle { Fill = Paint.Brush(Paint.Hex("#0A1217")) }); into.Children.Add(i); Pictures.Into(i, picture, wide, () => { if (into.Children.Contains(i)) draw(); });
    }
  }

  /// <summary>Thousands of games, but only the ones on screen exist as controls. Arrow keys and controllers walk through it by place in the list.</summary>
  class GameGrid : Canvas {
    readonly ScrollViewer scroll; readonly Func<Tile> make; readonly Func<Game, string> picture; readonly Dictionary<int, Tile> shown = new Dictionary<int, Tile>(); readonly Stack<Tile> spare = new Stack<Tile>(); List<Game> games = new List<Game>(); int across = 1; double wide, high; const double Gap = 18;
    public int Index { get; private set; }
    public GameGrid(ScrollViewer scroll, Func<Tile> make, Func<Game, string> picture) { this.scroll = scroll; this.make = make; this.picture = picture; scroll.ScrollChanged += (s, e) => Lay(); RequestBringIntoView += (s, e) => e.Handled = true; scroll.SizeChanged += (s, e) => { if (e.WidthChanged) { Clear(); Lay(); } }; }
    /// <summary>Always leaves room for the scroll bar. Otherwise the bar changes the width, the width changes the height, and the height hides the bar again, without end.</summary>
    double Room => scroll.ActualWidth - Margin.Left - Margin.Right - 12;
    public void Set(List<Game> list, int index = 0) { games = list; Index = Math.Max(0, Math.Min(index, list.Count - 1)); Clear(); Lay(); }
    public List<Game> Games => games;
    void Clear() { foreach (var t in shown.Values) { t.Visibility = Visibility.Collapsed; spare.Push(t); } shown.Clear(); }
    void Lay() {
      if (Room < 50) return; across = Math.Max(2, (int)((Room + Gap) / (168 + Gap))); wide = Math.Floor((Room - Gap * (across - 1)) / across); high = Math.Floor(wide * 1.34) + 54; Height = Math.Max(0, Math.Ceiling(games.Count / (double)across) * (high + Gap));
      int from = Math.Max(0, (int)((scroll.VerticalOffset - high) / (high + Gap))) * across, to = Math.Min(games.Count, ((int)((scroll.VerticalOffset + Math.Max(scroll.ViewportHeight, 400) + high * .5) / (high + Gap)) + 1) * across);
      foreach (var i in shown.Keys.Where(i => i < from || i >= to).ToList()) { var t = shown[i]; if (t.IsKeyboardFocused) continue; shown.Remove(i); t.Visibility = Visibility.Collapsed; spare.Push(t); }
      for (int i = from; i < to; i++) { if (shown.ContainsKey(i)) continue; Tile t; if (spare.Count > 0) t = spare.Pop(); else { t = make(); Children.Add(t); t.GotKeyboardFocus += (s, e) => { int at = shown.FirstOrDefault(x => x.Value == s).Key; if (!shown.TryGetValue(at, out var me) || me != s) return; Index = at; if (Mouse.LeftButton == MouseButtonState.Released) Bring(at); }; } t.Visibility = Visibility.Visible; t.Width = wide; t.Height = high; SetLeft(t, i % across * (wide + Gap)); SetTop(t, i / across * (high + Gap)); t.TabIndex = i; t.Show(games[i], picture(games[i])); shown[i] = t; }
    }
    public void Refresh(Game g) { foreach (var x in shown) if (x.Value.Game == g) x.Value.Show(g, picture(g)); }
    /// <summary>Scrolls so the whole game fits, with room for its outline.</summary>
    void Bring(int i) { double y = i / across * (high + Gap) + Margin.Top; if (y - 12 < scroll.VerticalOffset) scroll.ScrollToVerticalOffset(Math.Max(0, y - 12)); else if (y + high > scroll.VerticalOffset + scroll.ViewportHeight) scroll.ScrollToVerticalOffset(Math.Min(y - 12, y + high + 10 - scroll.ViewportHeight)); }
    public bool Go(int i) {
      if (games.Count == 0) return false; i = Math.Max(0, Math.Min(games.Count - 1, i)); Bring(i);
      scroll.UpdateLayout(); Index = i; Lay(); return shown.TryGetValue(i, out var t) && t.Focus();
    }
    /// <summary>False when there's nothing that way, so the focus can leave the grid.</summary>
    public bool Move(FocusNavigationDirection d) {
      switch (d) { case FocusNavigationDirection.Left: return Index % across > 0 && Go(Index - 1); case FocusNavigationDirection.Right: return Index % across < across - 1 && Index + 1 < games.Count && Go(Index + 1); case FocusNavigationDirection.Up: return Index >= across && Go(Index - across); default: return Index / across < (games.Count - 1) / across && Go(Math.Min(games.Count - 1, Index + across)); }
    }
    public int PageRows => Math.Max(1, (int)(scroll.ViewportHeight / (high + Gap))) * across;
    /// <summary>To the next or previous first letter, for long lists on a controller.</summary>
    public void Letter(int step, Func<Game, string> key) { if (games.Count == 0) return; string of(int i) { string k = key(games[i]); return k == "" ? "" : k.Substring(0, 1).ToUpperInvariant(); } int at = Index; string now = of(at); while (at + step >= 0 && at + step < games.Count && of(at) == now) at += step; if (step < 0) { now = of(at); while (at > 0 && of(at - 1) == now) at--; } Go(at); }
    protected override void OnPreviewKeyDown(KeyEventArgs e) {
      if (!(Keyboard.FocusedElement is Tile)) return; bool done = true;
      switch (e.Key) { case Key.Left: done = Move(FocusNavigationDirection.Left) || Index % across > 0; break; case Key.Right: Move(FocusNavigationDirection.Right); break; case Key.Up: done = Move(FocusNavigationDirection.Up); break; case Key.Down: Move(FocusNavigationDirection.Down); break; case Key.Home: Go(0); break; case Key.End: Go(games.Count - 1); break; case Key.PageDown: Go(Index + PageRows); break; case Key.PageUp: Go(Index - PageRows); break; default: done = false; break; }
      e.Handled = done; base.OnPreviewKeyDown(e);
    }
  }
}
