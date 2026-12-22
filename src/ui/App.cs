using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Pulsar {
  public static class Program {
    [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint flags);
    /// <summary>People run this from their Downloads folder, so nothing that happens to lie there may be loaded.</summary>
    [STAThread] public static void Main() { SetDefaultDllDirectories(0x800); Environment.CurrentDirectory = Environment.SystemDirectory; Run(); }
    [MethodImpl(MethodImplOptions.NoInlining)] static void Run() {
      string data = Environment.GetEnvironmentVariable("PULSAR_DATA"), name = "MixutinPulsar" + (data == null ? "" : "-test-" + (uint)data.ToLowerInvariant().GetHashCode());
      using (var one = new Mutex(true, "Local\\" + name, out bool first)) using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + name + "-wake")) {
        if (!first) { wake.Set(); return; }
        var app = new Application(); app.DispatcherUnhandledException += (s, e) => { e.Handled = true; Log(e.Exception); MessageBox.Show("Something went wrong: " + e.Exception.Message, "Pulsar", MessageBoxButton.OK, MessageBoxImage.Error); };
        Ui ui; try { ui = new Ui(data ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mixutin Pulsar")); } catch (Exception e) when (e is Problem || e is IOException || e is UnauthorizedAccessException) { Log(e); MessageBox.Show(e.Message + "\n\nNothing was changed. Try again in a moment.", "Pulsar can't start", MessageBoxButton.OK, MessageBoxImage.Error); return; } var wait = ThreadPool.RegisterWaitForSingleObject(wake, (s, t) => app.Dispatcher.BeginInvoke(new Action(ui.ToFront)), null, -1, false); app.Run(ui.Window); wait.Unregister(null); ui.Close();
      }
    }
    public static string LogFile; public static void Log(Exception e) { try { if (LogFile != null) File.AppendAllText(LogFile, DateTime.Now.ToString("s") + " " + e + "\r\n"); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { } }
  }

  /// <summary>The window and everything in it. The pages are in Pages.cs and Settings.cs, starting games in Play.cs.</summary>
  partial class Ui {
    public readonly Window Window; readonly string data; readonly State s; readonly Pad pad = new Pad(); readonly Covers covers; readonly Dictionary<string, object> named = new Dictionary<string, object>(); readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }, toast = new DispatcherTimer(); readonly UIElement live;
    string page = ""; Action back; Game open; bool padUsed; bool TestMode => Environment.GetEnvironmentVariable("PULSAR_DATA") != null;
    T Get<T>(string n) where T : class => (T)Window.FindName(n); Style St(string n) => (Style)Window.FindResource(n); Brush Br(string n) => (Brush)Window.FindResource(n);
    string StateFile => Path.Combine(data, "library.json"); string EmulatorDir => s.options.emulatorDir ?? Path.Combine(data, "Emulators"); string BackupDir => s.options.backupDir ?? Path.Combine(data, "Save backups"); Installer Installer => new Installer(EmulatorDir);

    public Ui(string data) {
      this.data = data = Path.GetFullPath(data); Directory.CreateDirectory(data); Program.LogFile = Path.Combine(data, "errors.log"); Setup.Notes = Path.Combine(data, "installs"); s = Store.Load(StateFile); covers = new Covers(Path.Combine(data, "covers"));
      using (var x = typeof(Ui).Assembly.GetManifestResourceStream("Main.xaml")) Window = (Window)XamlReader.Load(x); using (var x = typeof(Ui).Assembly.GetManifestResourceStream("app.ico")) Window.Icon = BitmapFrame.Create(x, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
      if (s.options.motion != null) Space.Moving = s.options.motion.Value; Space.Attach(Window); live = Space.Back(Window); Space.Choose(Get<Border>("Back"), live, s.options.sky); Get<Border>("Logo").Child = new Image { Source = new DrawingImage(Paint.Logo()) }; AutomationProperties.SetName(Get<Border>("Logo").Child, "Pulsar logo");
      foreach (var t in new[] { "Home", "Library", "Emulators", "Settings" }) { var r = new RadioButton { Content = t, Style = St("Tab"), GroupName = "tabs" }; string n = t; r.Checked += (o, e) => { if (page != n) Open(n); }; r.Click += (o, e) => { if (open != null) Open(n); }; Get<StackPanel>("Tabs").Children.Add(r); }
      Get<Button>("Shut").Click += (o, e) => Window.Close(); Get<Button>("Small").Click += (o, e) => Window.WindowState = WindowState.Minimized; Get<Button>("Large").Click += (o, e) => Window.WindowState = Window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; Window.StateChanged += (o, e) => { bool max = Window.WindowState == WindowState.Maximized; Get<Button>("Large").Content = max ? "\uE923" : "\uE922"; AutomationProperties.SetName(Get<Button>("Large"), max ? "Restore" : "Maximize"); Fit(); }; Window.SizeChanged += (o, e) => Fit();
      Get<Grid>("Root").Children.Add(ring); System.Windows.Controls.Panel.SetZIndex(ring, 99); Window.LayoutUpdated += (o, e) => Outline(); Window.GotKeyboardFocus += (o, e) => Outline(); follow = (o, e) => { Outline(); if (DateTime.UtcNow > followed) { CompositionTarget.Rendering -= follow; followed = default; } };
      save.Tick += (o, e) => { save.Stop(); SaveSoon(); }; toast.Tick += (o, e) => { toast.Stop(); Get<Border>("Toast").Visibility = Visibility.Collapsed; }; Window.PreviewKeyDown += Keys; Window.PreviewMouseDown += (o, e) => PadHints(false);
      Window.SourceInitialized += (o, e) => HwndSource.FromHwnd(new WindowInteropHelper(Window).Handle).AddHook(Hook); if (TestMode && Environment.GetEnvironmentVariable("PULSAR_QUIET") != null) { Window.ShowActivated = false; Window.WindowStartupLocation = WindowStartupLocation.Manual; Window.Left = Window.Top = 40; }
      pad.Listening = () => Window.IsActive || TestMode && Environment.GetEnvironmentVariable("PULSAR_PAD") != null; pad.Watching = () => playing != null && s.options.padQuit; pad.Quit = StopGame; pad.Press = b => { Press(b); Follow(); if (TestMode) Window.Dispatcher.BeginInvoke(new Action(() => AutomationProperties.SetHelpText(Window, (sheet != null ? "[sheet] " : "") + page + (open != null ? "/" + open.title : "") + ": " + AutomationProperties.GetName(At as DependencyObject ?? Window))), DispatcherPriority.Background); }; pad.Trigger = d => { if (page == "Library" && open == null && sheet == null) grid?.Letter(d, g => Names.Sort(g.title)); }; pad.Scroll = d => { var v = Scroller(); v?.ScrollToVerticalOffset(v.VerticalOffset + d); }; Window.Loaded += async (o, e) => { pad.Start(); await Agree(); if (!closing) Begin(); };
      Window.Closing += (o, e) => { if (ready || Idle && playing == null) { closing = true; return; } e.Cancel = true; if (!closing) AskClose(); }; Open(s.games.Count == 0 ? "Home" : s.options.tab == "Library" ? "Library" : "Home");
    }
    bool closing, ready, after; bool Idle => work == null && locked.Count == 0;
    async void AskClose() {
      if (playing != null) {
        int a = await Ask(played.title + " is still running", "Pulsar counts how long you play, and backs up your saves when the game ends.", "Close when the game ends", "Close now", "Cancel"); if (playing != null) { if (a == 0) { after = true; Window.WindowState = WindowState.Minimized; } if (a != 1) return; } else if (a < 0 || a == 2) return;
      }
      if (work != null || waiting != null) { aside = true; int a; try { a = await Ask("Stop what's running?", waiting != null ? "Something is still being installed. It's safe to stop: it starts over next time." : "A download is still going. It's safe to stop: nothing half-finished stays.", "Stop and close", "Keep going"); await Task.Yield(); } finally { aside = false; } if (a != 0) { if (showProgress != null && sheet == null) showProgress(); return; } }
      // Files that are being moved right now get to their place first.
      closing = true; line.Clear(); work?.Cancel(); waiting?.Cancel(); while (!Idle) { Busy("Closing in a moment"); await Task.Delay(100); } ready = true; Window.Close();
    }
    public void Close() { Count(); SaveNow(); NotesNow(); }
    void Changed() { save.Stop(); save.Start(); }
    Task saving; /// <summary>Works from a copy, off the screen's thread: a big library takes a second to write.</summary>
    async void SaveSoon() {
      if (saving?.IsCompleted == false) { save.Start(); return; } var o = new Options(); foreach (var p in typeof(Options).GetProperties()) if (p.CanWrite) p.SetValue(o, p.GetValue(s.options)); var c = new State { format = s.format, folders = s.folders.ToList(), games = s.games.Select(g => g.Copy()).ToList(), emulators = s.emulators.ToList(), engines = new Dictionary<string, string>(s.engines), options = o };
      try { await (saving = Task.Run(() => Store.Save(StateFile, c))); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log(e); if (Window.IsLoaded) Tell("Couldn't save your library: " + e.Message, true); }
    }
    void SaveNow() { try { saving?.Wait(); } catch (AggregateException) { } save.Stop(); try { Store.Save(StateFile, s); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log(e); if (Window.IsLoaded) Tell("Couldn't save your library: " + e.Message, true); } }
    public void ToFront() { if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal; Window.Activate(); }

    // ---- window size ----
    /// <summary>A borderless window covers the taskbar when it's maximized, unless Windows is told where to stop.</summary>
    IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled) {
      if (m == 0x24 && !full) { var mi = new MonitorInfo { Size = 40 }; if (GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) { var x = Marshal.PtrToStructure<MinMax>(l); x.PosX = mi.WorkL - mi.L; x.PosY = mi.WorkT - mi.T; x.SizeX = mi.WorkR - mi.WorkL; x.SizeY = mi.WorkB - mi.WorkT; var d = VisualTreeHelper.GetDpi(Window); x.MinX = (int)(Window.MinWidth * d.DpiScaleX); x.MinY = (int)(Window.MinHeight * d.DpiScaleY); Marshal.StructureToPtr(x, l, true); handled = true; } }
      return IntPtr.Zero;
    }
    [StructLayout(LayoutKind.Sequential)] struct MinMax { public int A, B, SizeX, SizeY, PosX, PosY, MinX, MinY, MaxX, MaxY; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size, L, T, R, B, WorkL, WorkT, WorkR, WorkB; public uint Flags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags); [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MonitorInfo i);
    bool full; WindowState before; void FullScreen(bool yes) { if (full == yes) return; full = yes; if (yes) { before = Window.WindowState; Window.WindowState = WindowState.Normal; Window.ResizeMode = ResizeMode.NoResize; Window.WindowState = WindowState.Maximized; } else { Window.ResizeMode = ResizeMode.CanResize; Window.WindowState = before; } Fit(); }
    /// <summary>Bigger letters and covers on a full screen, for reading from the couch.</summary>
    void Fit() {
      double w = Window.ActualWidth; double k = full && w > 1300 ? Math.Min(1.6, w / 1366) : 1; var f = Get<DockPanel>("Front"); if (!(f.LayoutTransform is ScaleTransform t) || Math.Abs(t.ScaleX - k) > .01) { f.LayoutTransform = new ScaleTransform(k, k); Get<Grid>("Over").LayoutTransform = new ScaleTransform(k, k); }
      Get<TextBlock>("Mark").Visibility = w / k < 860 ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- pages ----
    void Open(string name) {
      page = name; open = null; back = null; if (!again) { igdbId.Clear(); igdbKey.Clear(); } if (name == "Home" || name == "Library") { s.options.tab = name; Changed(); } foreach (RadioButton r in Get<StackPanel>("Tabs").Children) r.IsChecked = (string)r.Content == name; Space.Stage(name == "Home"); grid = null;
      var p = name == "Home" ? Home() : name == "Library" ? LibraryPage() : name == "Emulators" ? EmulatorsPage() : SettingsPage(); Show(p);
    }
    void Show(UIElement p) { var h = Get<Grid>("Host"); h.Children.Clear(); h.Children.Add(p); Space.Arrive(p); if (padUsed && !again) Window.Dispatcher.BeginInvoke(new Action(FocusFirst), DispatcherPriority.Loaded); Hints(); }
    /// <summary>Builds the page again after something changed, without losing the place on it.</summary>
    void Again() { if (sheet != null) { stale = true; return; } var v = Scroller(); double y = v?.VerticalOffset ?? 0; int caret = search != null && At == search ? search.CaretIndex : -1; string at = AutomationProperties.GetName(At as DependencyObject ?? Window); var was = new List<Control>(); Reach(Get<Grid>("Host"), was); int spot = was.IndexOf(At as Control), i = grid?.Index ?? 0; bool move = Space.Moving; Space.Moving = false; again = true; if (open != null) { var g = s.games.FirstOrDefault(x => x.id == open.id); if (g == null) Open(page); else GamePage(g); } else { string q = query; Open(page); query = q; } Space.Moving = move; again = false; Window.UpdateLayout(); if (grid != null) grid.Set(grid.Games, i); Scroller()?.ScrollToVerticalOffset(y); var now = new List<Control>(); Reach(Get<Grid>("Host"), now); if (at != "" && spot >= 0) (now.FirstOrDefault(c => AutomationProperties.GetName(c) == at) ?? now.ElementAtOrDefault(spot))?.Focus(); if (caret >= 0 && search != null) search.CaretIndex = caret; }
    bool stale, again;
    static T First<T>(DependencyObject x, Func<T, bool> ok) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(x); i++) { var c = VisualTreeHelper.GetChild(x, i); if (c is T t && ok(t)) return t; var r = First(c, ok); if (r != null) return r; } return null; }
    ScrollViewer Scroller() => First<ScrollViewer>(sheet != null ? (DependencyObject)Get<Grid>("Over") : Get<Grid>("Host"), v => v.Name != "PART_ContentHost");
    void FocusFirst() { if (sheet != null) return; if (grid != null && grid.Games.Count > 0) { grid.Go(grid.Index); return; } bool ok(Button b) => b.IsVisible && b.IsEnabled && b.Focusable; var h = Get<Grid>("Host"); (First<Button>(h, b => ok(b) && b.Style == St("Main")) ?? First<Button>(h, ok))?.Focus(); }

    // ---- keys and controllers ----
    void Keys(object o, KeyEventArgs e) {
      var k = e.Key == Key.System ? e.SystemKey : e.Key; bool typing = Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is PasswordBox; PadHints(false);
      if (k == Key.F11) { FullScreen(!full); e.Handled = true; } else if (k == Key.Escape) { if (sheet != null) CloseSheet(-1); else if (typing && query != "") { if (search != null) search.Text = ""; } else if (back != null) back(); else if (full) FullScreen(false); else return; e.Handled = true; }
      else if (sheet == null && k == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { if (page != "Library" || open != null) Open("Library"); Window.UpdateLayout(); search?.Focus(); e.Handled = true; } else if (sheet == null && !typing && k == Key.F5) { Scan(true); e.Handled = true; }
      else if (sheet == null && Keyboard.Modifiers == ModifierKeys.Control && k >= Key.D1 && k <= Key.D4) { Open((string)((RadioButton)Get<StackPanel>("Tabs").Children[k - Key.D1]).Content); e.Handled = true; }
    }
    void Press(Pad.B b) {
      PadHints(true); var at = At as UIElement; bool typing = at is TextBox || at is PasswordBox; if (at == null || at == Window || at is FrameworkElement f && !f.IsVisible) { if (sheet != null) First<Button>(Get<Grid>("Over"), x => x.IsVisible)?.Focus(); else FocusFirst(); if (b != Pad.B.B_ && b != Pad.B.Lb && b != Pad.B.Rb && b != Pad.B.Start) return; }
      switch (b) {
        case Pad.B.Up: Way(FocusNavigationDirection.Up, at); break; case Pad.B.Down: Way(FocusNavigationDirection.Down, at); break; case Pad.B.Left: Way(FocusNavigationDirection.Left, at); break; case Pad.B.Right: Way(FocusNavigationDirection.Right, at); break;
        case Pad.B.A: if (at is Tile t0) Play(t0.Game); else Push(at); break; case Pad.B.B_: if (sheet != null) CloseSheet(-1); else if (back != null) back(); else if (page != "Home") Open("Home"); break;
        case Pad.B.X: if (sheet == null && at is Tile t1) GamePage(t1.Game); break; case Pad.B.Y: if (sheet == null) { var g = (at as Tile)?.Game ?? open; if (g != null) Favourite(g); } break;
        case Pad.B.Lb: case Pad.B.Rb: if (sheet == null) { var tabs = Get<StackPanel>("Tabs").Children.Cast<RadioButton>().ToList(); int i = tabs.FindIndex(x => (string)x.Content == page) + (b == Pad.B.Rb ? 1 : tabs.Count - 1); Open((string)tabs[i % tabs.Count].Content); } break;
        case Pad.B.Start: if (sheet == null) Menu(); else CloseSheet(-1); break;
      }
    }
    /// <summary>Goes to the nearest row up or down, or the nearest thing on the same row. Windows' own way skips rows when things don't line up.</summary>
    void Way(FocusNavigationDirection d, UIElement at) {
      if (at is Tile && grid != null && grid.IsAncestorOf(at)) { if (grid.Move(d) || d != FocusNavigationDirection.Up) return; } var l = new List<Control>(); foreach (var x in sheet != null ? new DependencyObject[] { Get<Grid>("Over") } : new DependencyObject[] { Get<StackPanel>("Tabs"), Get<Grid>("Host") }) Reach(x, l);
      Rect box(UIElement x) => x.TransformToAncestor(Window).TransformBounds(new Rect(x.RenderSize)); if (!Window.IsAncestorOf(at)) { FocusFirst(); return; } var me = box(at); double mid(Rect r) => (r.Top + r.Bottom) / 2; bool up = d == FocusNavigationDirection.Up, left = d == FocusNavigationDirection.Left; var all = l.Where(c => c != at).Select(c => new { c, r = box(c) }).ToList(); Control to = null;
      if (up || d == FocusNavigationDirection.Down) { double gap(Rect r) => up ? me.Top - r.Bottom : r.Top - me.Bottom; var rows = all.Where(x => gap(x.r) > -3).ToList(); if (rows.Count > 0) { double near = rows.Min(x => gap(x.r)); to = rows.Where(x => gap(x.r) < near + 14).OrderBy(x => Math.Max(0, Math.Max(x.r.Left - me.Right, me.Left - x.r.Right))).ThenBy(x => Math.Abs(x.r.Left - me.Left)).First().c; } }
      else to = all.Where(x => x.r.Top < me.Bottom && x.r.Bottom > me.Top && (left ? x.r.Right <= me.Left + 3 : x.r.Left >= me.Right - 3)).OrderBy(x => left ? me.Left - x.r.Right : x.r.Left - me.Right).ThenBy(x => Math.Abs(mid(x.r) - mid(me))).FirstOrDefault()?.c;
      if (to != null && to.Focus()) to.BringIntoView();
    }
    static void Reach(DependencyObject x, List<Control> into) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(x); i++) { var c = VisualTreeHelper.GetChild(x, i); if (c is UIElement u && !u.IsVisible) continue; if ((c is ButtonBase && !(c is RepeatButton) || c is TextBox || c is PasswordBox) && c is Control k && k.Focusable && k.IsEnabled) into.Add(k); else Reach(c, into); } }
    IInputElement At => Keyboard.FocusedElement ?? FocusManager.GetFocusedElement(Window);
    /// <summary>Presses whatever has the focus, the same way a screen reader would.</summary>
    static void Push(UIElement x) { if (x is RadioButton r) r.IsChecked = true; else if (x is ToggleButton t) t.IsChecked = !(t.IsChecked ?? false); else if (x is Button b && b.IsEnabled) b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
    async void Menu() { switch (await Pick("Menu", null, new[] { full ? "Leave full screen" : "Full screen", "Look for new games", "Close Pulsar" })) { case 0: FullScreen(!full); break; case 1: Scan(true); break; case 2: Window.Close(); break; } }
    /// <summary>Windows only outlines the chosen button after a key press, so a controller needs its own outline.</summary>
    readonly Border ring = new Border { BorderBrush = Paint.Brush(Paint.Hex("#7DF9D0")), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(9), IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    void Outline() {
      var at = padUsed ? At as Control : null; bool on = at != null && at != Window && !(at is Tile) && at.IsVisible && Window.IsAncestorOf(at) && (sheet == null || Get<Grid>("Over").IsAncestorOf(at)); var see = on ? Visibility.Visible : Visibility.Collapsed; if (ring.Visibility != see) ring.Visibility = see; if (!on) return;
      var r = at.TransformToAncestor(Get<Grid>("Root")).TransformBounds(new Rect(at.RenderSize)); r.Inflate(4, 4); var m = new Thickness(Math.Round(r.Left), Math.Round(r.Top), 0, 0); if (ring.Margin == m && ring.Width == Math.Round(r.Width) && ring.Height == Math.Round(r.Height)) return; ring.Margin = m; ring.Width = Math.Round(r.Width); ring.Height = Math.Round(r.Height);
    }
    /// <summary>Pages and questions slide in, so the outline goes along for a moment.</summary>
    EventHandler follow; DateTime followed; void Follow() { if (!padUsed) return; if (followed == default) CompositionTarget.Rendering += follow; followed = DateTime.UtcNow.AddMilliseconds(700); }
    void PadHints(bool on) { if (padUsed == on) return; padUsed = on; Outline(); Get<TextBlock>("Lb").Visibility = Get<TextBlock>("Rb").Visibility = on ? Visibility.Visible : Visibility.Collapsed; Hints(); }
    void Hints() {
      var h = Get<Border>("Hints"); h.Visibility = padUsed ? Visibility.Visible : Visibility.Collapsed; var row = Get<StackPanel>("HintRow"); row.Children.Clear(); if (!padUsed) return;
      var l = must ? new[] { "A", "Agree" } : sheet != null ? new[] { "A", "Choose", "B", "Cancel" } : open != null ? new[] { "A", "Choose", "Y", "Favourite", "B", "Back" } : page == "Library" ? new[] { "A", "Play", "X", "Details", "Y", "Favourite", "LT RT", "Jump by letter", "Start", "Menu" } : page == "Home" ? new[] { "A", "Play", "X", "Details", "Y", "Favourite", "Start", "Menu" } : new[] { "A", "Choose", "B", "Home", "Start", "Menu" };
      for (int i = 0; i < l.Length; i += 2) { row.Children.Add(new Border { BorderBrush = Br("Signal"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 1, 7, 1), Child = T(l[i], null, 12.5, Br("Signal")) }); row.Children.Add(T(l[i + 1], null, 13.5, null, 8, 1, 24)); }
    }

    // ---- small parts ----
    TextBlock T(string text, string style = null, double size = 0, Brush color = null, double left = 0, double top = 0, double right = 0, double bottom = 0) { var t = new TextBlock { Text = text, Margin = new Thickness(left, top, right, bottom) }; if (style != null) t.Style = St(style); if (size > 0) t.FontSize = size; if (color != null) t.Foreground = color; return t; }
    Button Bt(string text, string style, Action click, string name = null) { var b = new Button { Content = text, Style = St(style) }; if (name != null) AutomationProperties.SetName(b, name); else AutomationProperties.SetName(b, text); b.Click += (o, e) => click(); return b; }
    static StackPanel Row(params UIElement[] x) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (FrameworkElement e in x) { if (p.Children.Count > 0 && e.Margin.Left == 0) e.Margin = new Thickness(10, e.Margin.Top, e.Margin.Right, e.Margin.Bottom); p.Children.Add(e); } return p; }
    static WrapPanel Wrap(params UIElement[] x) { var p = new WrapPanel(); foreach (FrameworkElement e in x) { e.Margin = new Thickness(0, 0, 10, 10); p.Children.Add(e); } return p; }
    static ScrollViewer Rolled(UIElement x) => new ScrollViewer { Content = x, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    Border Panel(UIElement x) => new Border { Background = Br("Panel"), BorderBrush = Br("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 12), Child = x };
    void Tell(string text, bool bad = false) { var b = Get<Border>("Toast"); b.BorderBrush = bad ? Br("Warm") : Br("Signal"); Get<TextBlock>("ToastText").Text = text; b.Visibility = Visibility.Visible; toast.Interval = TimeSpan.FromSeconds(bad ? 9 : 5); toast.Stop(); toast.Start(); }
    void Web(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { Tell("No browser opened. The address is " + url, true); } }
    void Folder(string dir, string select = null) { try { if (select == null) { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true })?.Dispose(); } else Process.Start("explorer.exe", "/select,\"" + select + "\"")?.Dispose(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is IOException || e is UnauthorizedAccessException) { Tell("Couldn't open the folder: " + e.Message, true); } }

    // ---- no piracy ----
    public const string Honest = "Only play games you own and copied yourself. Pulsar has no games, BIOS files or keys in it. It won't get them for you, link to them or help you find them.";
    /// <summary>Comes before anything else the first time, also for people who had Pulsar before this was here. Only the button closes it.</summary>
    async Task Agree() {
      if (s.options.agreed) return; must = true; var b = Bt("I only play my own games", "Main", () => { must = false; CloseSheet(0); }); b.HorizontalAlignment = HorizontalAlignment.Left; var p = new StackPanel(); p.Children.Add(T(Honest, "Note", 16, Br("Ink"), 0, 12)); p.Children.Add(T("You can read this again in Settings.", "Note", 13, null, 0, 12, 0, 20)); p.Children.Add(b);
      await Sheet("Pulsar does NOT support piracy", null, p, 560, b); if (closing) return; s.options.agreed = true; SaveNow();
    }
    bool must;

    // ---- questions, inside the window so a controller can answer them ----
    TaskCompletionSource<int> sheet; IInputElement held;
    Task<int> Ask(string title, string text, params string[] buttons) { var p = new WrapPanel { Margin = new Thickness(0, 20, 0, -10) }; for (int i = 0; i < buttons.Length; i++) { int n = i; var b = Bt(buttons[i], i == 0 ? "Main" : "Plain", () => CloseSheet(n)); b.Margin = new Thickness(0, 0, 10, 10); p.Children.Add(b); } return Sheet(title, text, p, 520); }
    Task<int> Pick(string title, string text, IList<string> items, int now = -1) {
      var l = new StackPanel(); Button first = null; for (int i = 0; i < items.Count; i++) { int n = i; var b = Bt(items[i], "Pick", () => CloseSheet(n)); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Margin = new Thickness(4, 4, 8, 4); if (i == now) { b.BorderBrush = Br("Signal"); first = b; } l.Children.Add(b); }
      return Sheet(title, text, new ScrollViewer { Content = l, MaxHeight = 420, Margin = new Thickness(-4, 14, -4, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, 460, first);
    }
    Task<int> Sheet(string title, string text, UIElement body, double wide, UIElement first = null) {
      if (sheet != null) CloseSheet(-1); held = At; var mine = sheet = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously); var p = new StackPanel(); p.Children.Add(T(title, "H2")); if (text != null) p.Children.Add(T(text, "Note", 14.5, null, 0, 8)); p.Children.Add(body);
      var o = Get<Grid>("Over"); o.Children.Clear(); var box = new Border { Background = Paint.Brush(Paint.Hex("#0C161B")), BorderBrush = Paint.Brush(Paint.Hex("#3A565D")), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(26, 22, 26, 22), Width = wide, MaxWidth = 640, Margin = new Thickness(20), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Child = p }; AutomationProperties.SetName(box, title); o.Children.Add(box); o.Visibility = Visibility.Visible; Get<DockPanel>("Front").IsHitTestVisible = false; KeyboardNavigation.SetTabNavigation(Get<DockPanel>("Front"), KeyboardNavigationMode.None); Space.Arrive(box); Hints();
      Window.Dispatcher.BeginInvoke(new Action(() => { if (sheet == mine) (first ?? First<Control>(o, c => c.IsVisible && c.Focusable && !(c is ScrollViewer)))?.Focus(); }), DispatcherPriority.Input); return mine.Task;
    }
    void CloseSheet(int answer) { var t = sheet; if (t == null || must) return; sheet = null; Get<Grid>("Over").Visibility = Visibility.Collapsed; Get<Grid>("Over").Children.Clear(); Get<DockPanel>("Front").IsHitTestVisible = true; KeyboardNavigation.SetTabNavigation(Get<DockPanel>("Front"), KeyboardNavigationMode.Continue); if (held is UIElement u && u.IsVisible) u.Focus(); Hints(); if (stale) { stale = false; Again(); } t.SetResult(answer); }
    /// <summary>A question with one line to type. Null when it's cancelled.</summary>
    async Task<string> Type(string title, string text, string now, int most = 200, string yes = "Save") { var box = new TextBox { Text = now, MaxLength = most }; if (most > 1000) { box.TextWrapping = TextWrapping.Wrap; box.Height = 190; box.VerticalContentAlignment = VerticalAlignment.Top; box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; } AutomationProperties.SetName(box, title); var ok = Bt(yes, "Main", () => CloseSheet(0)); ok.IsDefault = true; var row = Row(ok, Bt("Cancel", "Plain", () => CloseSheet(-1))); row.Margin = new Thickness(0, 16, 0, 0); var p = new StackPanel { Margin = new Thickness(0, 14, 0, 0) }; p.Children.Add(box); p.Children.Add(row); box.SelectAll(); return await Sheet(title, text, p, 480, box) == 0 ? box.Text.Trim() : null; }

    // ---- Windows' own folder and file windows ----
    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpen { }
    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFileDialog { [PreserveSig] int Show(IntPtr parent); void a1(); void a2(); void a3(); void a4(); void a5(); void SetOptions(uint o); void a7(); void a8(); void SetFolder(IShellItem i); void a10(); void a11(); void a12(); void a13(); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void a15(); void a16(); void GetResult(out IShellItem i); }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem { void a1(); void a2(); void GetDisplayName(uint k, [MarshalAs(UnmanagedType.LPWStr)] out string s); }
    string PickFolder(string title) { var d = (IFileDialog)new FileOpen(); try { d.SetOptions(0x20 | 0x40 | 0x800); d.SetTitle(title); if (d.Show(new WindowInteropHelper(Window).Handle) != 0) return null; d.GetResult(out var i); i.GetDisplayName(0x80058000, out var p); return p; } catch (COMException e) { Tell("That folder can't be used: " + e.Message, true); return null; } finally { Marshal.ReleaseComObject(d); } }
    string PickFile(string title, string filter) { var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true }; return d.ShowDialog(Window) == true ? d.FileName : null; }
  }
}
