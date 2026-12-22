using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace Pulsar {
  /// <summary>The pulsar, worked out live on the graphics card. The program for it is ui/pulsar.fx.</summary>
  class PulsarEffect : ShaderEffect {
    static DependencyProperty Value<T>(string name, int slot) => DependencyProperty.Register(name, typeof(T), typeof(PulsarEffect), new UIPropertyMetadata(default(T), PixelShaderConstantCallback(slot)));
    public static readonly DependencyProperty Grain = RegisterPixelShaderSamplerProperty("Grain", typeof(PulsarEffect), 0, SamplingMode.Bilinear), Size = Value<Point>("Size", 0), Place = Value<Point3D>("Place", 1), Time = Value<double>("Time", 2), Dim = Value<double>("Dim", 3), Flash = Value<double>("Flash", 4), Look = Value<Point>("Look", 5);
    const int Slots = 512; // more than fxc says the program needs, and what every shader 3 card has
    public static bool Works => RenderCapability.Tier >> 16 > 1 && RenderCapability.IsPixelShaderVersionSupported(3, 0) && RenderCapability.MaxPixelShaderInstructionSlots(3, 0) >= Slots;
    public PulsarEffect() {
      var p = new PixelShader { ShaderRenderMode = ShaderRenderMode.HardwareOnly }; using (var s = typeof(PulsarEffect).Assembly.GetManifestResourceStream("pulsar.ps")) p.SetStreamSource(s); PixelShader = p; SetValue(Grain, new ImageBrush(Noise()));
      foreach (var x in new[] { Grain, Size, Place, Time, Dim, Flash, Look }) UpdateShaderValue(x);
    }
    /// <summary>64 by 64 random heights with smooth hills between them, repeating at the edges.</summary>
    static BitmapSource Noise() {
      const int cells = 64, px = 512; var r = new Random(5); var h = new double[cells, cells]; for (int y = 0; y < cells; y++) for (int x = 0; x < cells; x++) h[x, y] = r.NextDouble(); var b = new byte[px * px * 4];
      for (int y = 0; y < px; y++) for (int x = 0; x < px; x++) { double u = x / 8.0, v = y / 8.0; int i = (int)u, j = (int)v; u -= i; v -= j; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); int k = (i + 1) % cells, l = (j + 1) % cells; byte n = (byte)(255 * ((h[i, j] * (1 - u) + h[k, j] * u) * (1 - v) + (h[i, l] * (1 - u) + h[k, l] * u) * v)); int o = (y * px + x) * 4; b[o] = b[o + 1] = b[o + 2] = n; b[o + 3] = 255; }
      var s = BitmapSource.Create(px, px, 96, 96, PixelFormats.Bgra32, null, b, px * 4); s.Freeze(); return s;
    }
  }

  /// <summary>Everything that moves. One clock for all of it, and it stands still while a game or another window is in front.</summary>
  static class Space {
    /// <summary>Follows "Animation effects" in the Windows settings until the user decides.</summary>
    public static bool Moving = SystemParameters.ClientAreaAnimation && RenderCapability.Tier > 0;
    static readonly List<Action<double>> parts = new List<Action<double>>(); static TimeSpan last; static double time = 40; static bool on;
    static PulsarEffect star; static readonly double[] at = { .74, .40, .62, 1 }; static bool front = true; static double flash, dive; static Point mouse, look; static UIElement still;
    public static double Clock => time;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
    public static void Attach(Window w) {
      w.SourceInitialized += (s, e) => { int yes = 1; try { DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref yes, 4); } catch (DllNotFoundException) { } }; // dark edge on Windows 11
      w.Activated += (s, e) => { dive = 0; Run(true); }; w.Deactivated += (s, e) => Run(false); w.StateChanged += (s, e) => { if (w.WindowState == WindowState.Minimized) Run(false); };
    }
    static void Run(bool go) { go &= Moving; if (go == on) return; on = go; last = TimeSpan.Zero; if (go) CompositionTarget.Rendering += Tick; else CompositionTarget.Rendering -= Tick; }
    static void Tick(object s, EventArgs e) {
      var now = ((RenderingEventArgs)e).RenderingTime; if (last == TimeSpan.Zero) last = now; double d = (now - last).TotalSeconds; if (d < .022) return; // about 40 pictures a second is plenty
      last = now; d = Math.Min(d, .1); time += d; for (int i = parts.Count - 1; i >= 0; i--) parts[i](time); Fly(d);
    }
    public static void Each(Action<double> part) => parts.Add(part);
    public static void Stop(Action<double> part) => parts.Remove(part);
    public static void Move(bool yes) { Moving = yes; Run(yes); }

    /// <summary>What fills the back of the window: the live pulsar, or a still sky on a PC that can't draw it.</summary>
    public static UIElement Back(Window w) {
      if (!PulsarEffect.Works) return Still(); star = new PulsarEffect(); var sky = new Rectangle { Fill = Brushes.Black, Effect = star }; sky.SizeChanged += (s, e) => { star.SetValue(PulsarEffect.Size, new Point(e.NewSize.Width, e.NewSize.Height)); if (!on) Fly(9); };
      w.PreviewMouseMove += (s, e) => { var p = e.GetPosition(w); mouse = new Point(p.X / w.ActualWidth - .5, .5 - p.Y / w.ActualHeight); }; return new Border { Child = sky, IsHitTestVisible = false, CacheMode = new BitmapCache(.7) };
    }
    public static void Choose(Border back, UIElement live, bool wanted) => back.Child = wanted ? live : still ?? (still = Still());
    /// <summary>On the home page the pulsar has the stage. Everywhere else it moves aside and dims.</summary>
    public static void Stage(bool home) { front = home; if (!on) Fly(9); }
    public static void Flash() { if (Moving) flash = 1; }
    /// <summary>Flies at the star while a game starts, until the window is used again.</summary>
    public static void Dive() { if (Moving) { dive = 1; flash = 1; } }
    static void Fly(double d) {
      if (star == null) return; flash = Math.Max(0, flash - d / 1.2); var to = dive > 0 ? new[] { .6, .48, 2.6, 1.15 } : front ? new[] { .74, .40, .62, 1 } : new[] { .93, .1, .5, .34 }; double k = 1 - Math.Exp(-d / (dive > 0 ? .6 : .2)); for (int i = 0; i < 4; i++) at[i] += (to[i] - at[i]) * k;
      k = 1 - Math.Exp(-d / .5); look = new Point(look.X + (mouse.X - look.X) * k, look.Y + (mouse.Y - look.Y) * k); star.SetValue(PulsarEffect.Place, new Point3D(at[0], at[1], at[2])); star.SetValue(PulsarEffect.Dim, at[3]); star.SetValue(PulsarEffect.Flash, flash); star.SetValue(PulsarEffect.Look, look); star.SetValue(PulsarEffect.Time, time);
    }
    static UIElement Still() {
      const int size = 1600; var r = new Random(11); var v = new DrawingVisual(); using (var c = v.RenderOpen()) for (int i = 0; i < 420; i++) { double light = r.NextDouble(); var k = light > .8 ? Color.FromRgb(255, 214, 190) : Color.FromRgb(176, 232, 232); k.A = (byte)(50 + 150 * light); c.DrawEllipse(new SolidColorBrush(k), null, new Point(r.Next(size), r.Next(size)), .5 + light, .5 + light); }
      var b = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return new Image { Source = b, Stretch = Stretch.UniformToFill, IsHitTestVisible = false };
    }

    static readonly IEasingFunction soft = new CubicEase { EasingMode = EasingMode.EaseOut };
    /// <summary>A short fade when a page opens.</summary>
    public static void Arrive(UIElement x) { if (!Moving) return; var m = new TranslateTransform(); x.RenderTransform = m; x.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { FillBehavior = FillBehavior.Stop }); m.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = soft }); }
    public static void Scale(FrameworkElement x, double to) {
      var s = x.RenderTransform as ScaleTransform; if (s == null || s.IsFrozen) { x.RenderTransformOrigin = new Point(.5, .5); x.RenderTransform = s = new ScaleTransform(); } if (!Moving) { s.ScaleX = s.ScaleY = 1; return; }
      var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(170)) { EasingFunction = soft }; s.BeginAnimation(ScaleTransform.ScaleXProperty, a); s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }
  }
}
