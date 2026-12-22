using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Pulsar {
  /// <summary>Things that take a while: looking for games and emulators, downloads, and playing.</summary>
  partial class Ui {
    CancellationTokenSource scanning; /* an install or core download that's going on */ CancellationTokenSource work; string workOn; double workDone; Process playing; Game played; long since, had; DispatcherTimer minute;
    /// <summary>Emulators whose files or saves are being changed. Nothing else may touch those, and the window stays until it's done.</summary>
    readonly HashSet<string> locked = new HashSet<string>();
    async Task<bool> Hold(string id) {
      string name = Emulators.Get(id).Name; for (int k = 0; locked.Contains(id); k++) { if (workOn == name || k > 150) { Tell("Pulsar is still busy with " + name + ". Try again when that's done."); return false; } await Task.Delay(100); }
      locked.Add(id); return true;
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out long t);
    /// <summary>Seconds this PC has been awake. The clock on the wall also runs while it sleeps, and people change it.</summary>
    static long Awake() { QueryUnbiasedInterruptTime(out long t); return t / 10000000; }
    void Count() { if (played != null) played.seconds = had + Math.Max(0, Awake() - since); }
    void Busy(string text) => Get<TextBlock>("Busy").Text = text ?? "";

    async void Begin() {
      try { var n = LoadNotes(); Installer.Sweep(); await LookForEmulators(); await n; if (s.folders.Count > 0 || s.emulators.Any(i => Folders.Games(i) != null)) await ScanNow(false); await Learn(); await FetchCovers(); } catch (Exception e) when (!(e is OutOfMemoryException)) { Program.Log(e); Tell("Something went wrong while starting: " + e.Message, true); }
    }
    /// <summary>Emulators the user already has. One of each kind is used: the one chosen before, then the app's own, then the first found.</summary>
    async Task LookForEmulators() {
      Busy("Looking for emulators"); var extra = new List<string> { EmulatorDir }; string only = TestMode ? Environment.GetEnvironmentVariable("PULSAR_FIND") : null; var l = await Task.Run(() => only == "none" ? new List<Installed>() : Finder.All(extra)); Busy(null); bool any = false;
      foreach (var i in l) if (Scanner.Under(i.exe, EmulatorDir)) { string v = Installer.Version(Installer.Dir(Emulators.Get(i.id))); i.managed = v != null && Scanner.Under(i.exe, Installer.Dir(Emulators.Get(i.id))); if (i.managed) i.version = v; }
      foreach (var i in l.OrderByDescending(i => i.managed)) { if (s.emulators.Any(x => x.id == i.id && x.There)) continue; s.emulators.RemoveAll(x => x.id == i.id); s.emulators.Add(i); any = true; } if (any) { pictures.Clear(); Changed(); if (sheet == null || page == "Emulators") Again(); }
    }

    // ---- scanning ----
    void AddFolder() {
      var f = PickFolder("Pick a folder with your games"); if (f == null) return; if (s.folders.Any(x => string.Equals(x.TrimEnd('\\'), f.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) { Tell("That folder is already in the list."); return; }
      s.folders.Add(f); Changed(); Again(); Scan(true);
    }
    async void Scan(bool tell) { try { await ScanNow(tell); await Learn(); await FetchCovers(); } catch (Exception e) when (!(e is OutOfMemoryException)) { Program.Log(e); Tell("The scan stopped: " + e.Message, true); } }
    bool looked;
    async Task ScanNow(bool tell) {
      var inside = s.emulators.Where(i => i.There).Select(Folders.Games).Where(d => d != null).ToList(); if (s.folders.Count == 0 && inside.Count == 0) { if (tell) Tell("Add a game folder first."); return; } scanning?.Cancel(); var me = scanning = new CancellationTokenSource(); var folders = s.folders.ToList(); var known = s.games.Select(g => g.Copy()).ToList(); var lists = new TitleLists(Path.Combine(data, "titles"), s.options.titles); var avoid = s.emulators.Select(i => i.Dir).Concat(new[] { EmulatorDir, data }).ToList(); var r = new ScanResult(); DateTime shown = DateTime.MinValue;
      Busy("Looking for games"); List<Game> l; try { l = await Task.Run(() => new Scanner(lists.For, avoid).Run(folders, known, r, (d, n) => { if ((DateTime.UtcNow - shown).TotalMilliseconds < 200) return; shown = DateTime.UtcNow; Window.Dispatcher.BeginInvoke(new Action(() => { if (scanning == me) Busy("Looking for games: " + n); })); }, me.Token, inside)); } catch (OperationCanceledException) { return; }
      if (scanning != me) return; scanning = null; looked = true; Busy(null); var now = s.games.ToDictionary(g => g.id); foreach (var g in l) if (now.TryGetValue(g.id, out var o)) { int disc = g.disc; if (o.ownSystem && o.system != g.system) g.full = null; Scanner.Keep(o, g); if (g.discs == null) g.disc = 0; o.Become(g); } s.games = l.Select(g => now.TryGetValue(g.id, out var o) ? o : g).ToList(); pictures.Clear(); Changed(); Again();
      if (tell || r.Added > 0) Tell((r.Added == 0 ? "No new games." : r.Added == 1 ? "Found 1 new game." : "Found " + r.Added + " new games.") + (r.Unsure > 0 ? " " + r.Unsure + (r.Unsure == 1 ? " needs you to pick its console." : " need you to pick their console.") : "") + (r.Unreadable.Count > 0 ? " " + r.Unreadable.Count + (r.Unreadable.Count == 1 ? " folder couldn't be read: " : " folders couldn't be read, such as ") + r.Unreadable[0] : "") + (lists.Failed && s.options.titles ? " Without internet the names come from the files." : ""), r.Unreadable.Count > 0);
    }
    bool fetching; async Task FetchCovers() {
      var secret = Covers.Unlock(s.options.igdbSecret); if (fetching || string.IsNullOrEmpty(s.options.igdbId) || secret == null) return; fetching = true; int n = 0; try {
        var look = Mine.Where(g => !g.missing && g.system != null && !g.noCover).Select(g => g.Copy()).ToList(); var em = s.emulators.ToList(); var todo = await Task.Run(() => look.Where(g => covers.Local(g, em) == null).Select(g => g.id).ToList()); foreach (var id in todo) {
          var g = s.games.FirstOrDefault(x => x.id == id); if (g == null || Covers.Unlock(s.options.igdbSecret) == null) continue; Busy("Getting covers: " + ++n + " of " + todo.Count); var f = await covers.Fetch(g, s.options.igdbId, secret, CancellationToken.None); g = s.games.FirstOrDefault(x => x.id == id); if (g == null) continue; if (f == null) g.noCover = true; else { pictures[g.id] = f; grid?.Refresh(g); } if (n % 20 == 0) Changed();
        }
        if (n > 0) { Changed(); Again(); }
      } catch (Problem p) { Tell("Covers from IGDB: " + p.Message, true); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Tell("Couldn't save a cover: " + x.Message, true); } finally { fetching = false; Busy(null); }
    }

    // ---- installing ----
    async Task<bool> Install(Emulator e) {
      if (work != null) { Tell("Wait for " + workOn + " to finish first."); return false; } if (!await Hold(e.Id)) return false; if (work != null || closing) { locked.Remove(e.Id); return false; } var me = work = new CancellationTokenSource(); workOn = e.Name; workDone = 0; if (page == "Emulators") Again(); Work(); try {
        var r = await Releases.Newest(e, me.Token); var had = s.emulators.FirstOrDefault(i => i.id == e.Id); var x = await Installer.Install(e, r, new Progress<double>(d => { if (work == me) { workDone = d; Work(); } }), me.Token);
        if (had == null || had.managed || !had.There) { s.emulators.RemoveAll(i => i.id == e.Id); s.emulators.Add(x); } newest[e.Id] = r.Version; pictures.Clear(); Changed(); Space.Flash(); Tell(e.Name + " " + r.Version + " is ready."); return true;
      } catch (OperationCanceledException) { Tell(e.Name + " was stopped."); return false; } catch (Problem p) { Tell(p.Message, true); return false; } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Tell("That didn't work: " + x.Message, true); return false; } finally { locked.Remove(e.Id); work = null; workOn = null; Work(); Again(); }
    }
    /// <summary>Several can be picked at once. They download one after another.</summary>
    readonly List<Emulator> line = new List<Emulator>();
    async void InstallNext(Emulator e) { if (work != null) { if (!line.Contains(e) && workOn != e.Name) line.Add(e); Again(); return; } await Install(e); Next(); }
    /// <summary>Goes on with the waiting ones, whoever used the line last.</summary>
    void Next() { if (chain || work != null || line.Count == 0 || closing) return; var n = line[0]; line.RemoveAt(0); InstallNext(n); }
    bool chain;
    async Task<bool> GetCore(Installed ra, string core) {
      if (work != null) { Tell("Wait for " + workOn + " to finish first."); return false; } var me = work = new CancellationTokenSource(); workOn = Emulators.GetCore(core).Name; workDone = 0; Work(); try { await Installer.GetCore(ra, core, new Progress<double>(d => { if (work == me) { workDone = d; Work(); } }), me.Token); return true; } catch (OperationCanceledException) { return false; } catch (Problem p) { Tell(p.Message, true); return false; } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Tell("That didn't work: " + x.Message, true); return false; } finally { work = null; workOn = null; Work(); }
    }
    /// <summary>Shows how far a download is, at the top and on the emulator's own row.</summary>
    void Work() { Busy(work == null ? null : workDone < 0 ? "Unpacking " + workOn : "Getting " + workOn + ": " + (int)(workDone * 100) + "%"); if (bar != null) { bar.IsIndeterminate = workDone < 0; bar.Value = Math.Max(0, workDone); } if (sheetBar != null && work != null) { sheetBar.IsIndeterminate = workDone < 0; sheetBar.Value = Math.Max(0, workDone); sheetText.Text = workDone < 0 ? "Unpacking " + workOn : "Getting " + workOn + ": " + (int)(workDone * 100) + "%"; } }
    ProgressBar bar;

    // ---- playing ----
    async void Play(Game g) { try { await PlayNow(g); } catch (OperationCanceledException) { } catch (Problem p) { Tell(p.Message, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { Program.Log(e); Tell("The game didn't start: " + e.Message, true); } }
    async Task PlayNow(Game g) {
      if (playing != null) { Tell("Close " + played.title + " first."); return; } if (g.Console == null) { Tell("Pick a console for this game first."); PickConsole(g); return; } if (!File.Exists(g.Playing)) { Tell("The file isn't there any more: " + g.Playing, true); return; }
      if (chain) { Tell("Wait for the other game to get ready first."); return; } Tuple<Installed, string> x; try { chain = true; x = await Prepare(g); } finally { chain = false; Next(); } if (x == null || playing != null || closing) return; Installed i = x.Item1; string core = x.Item2, file = g.Playing; if (!await Hold(i.id)) return; Process p; try {
        if (playing != null) return; if (!i.There) { Tell(Emulators.Get(i.id).Name + " isn't there any more.", true); return; } if (g.discs != null && i.id == "retroarch" && g.disc == 0) file = Launcher.DiscList(g, Path.Combine(data, "discs")); var st = await Task.Run(() => Launcher.Build(i, core, g.system, file, s.options.fullscreen));
        if (closing) return; var play = file; await Task.Run(() => Setup.Started(i, play)); if (closing) return; p = Process.Start(new ProcessStartInfo(st.Exe, st.Arguments) { WorkingDirectory = st.Folder, UseShellExecute = false }); playing = p; played = g; since = Awake(); had = g.seconds;
      } finally { locked.Remove(i.id); }
      g.plays++; g.last = DateTime.UtcNow.ToString("o"); Changed(); Space.Dive(); Busy("Playing " + g.title);
      // Written down every minute, so the time isn't lost when the PC goes off.
      minute = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) }; minute.Tick += (o, e) => { Count(); Changed(); }; minute.Start(); int code = await Task.Run(() => { p.WaitForExit(); try { return p.ExitCode; } catch (InvalidOperationException) { return 0; } }); Ended(p, i, code);
    }
    /// <summary>Everything between pressing Play and the game: gets the emulator and core, sets them up, and helps with files from the user's own console. Null when the user stops or something can't be had.</summary>
    async Task<Tuple<Installed, string>> Prepare(Game g) {
      string engine = Launcher.Engine(s, g), core = Emulators.EngineCore(engine); var e = Emulators.Get(Emulators.EngineEmulator(engine)); var i = Emu(engine); skipped = false;
      if (g.locked && await Ask("This copy is encrypted", Firmware.Locked(g.system, e.Name), "OK", "Try anyway") != 1) return null;
      if (i == null && !e.CanInstall) { if (await Ask(g.Console.Name + " games play in " + e.Name, e.Note, "Open the official page", "Not now") == 0) Web(e.Home); return null; }
      if (i == null || core != null && !File.Exists(Folders.CoreFile(i, core))) {
        if (!await Ready(g, e, core, async stopped => { if (Emu(engine) == null && !await Install(e)) return false; i = Emu(engine); if (stopped() || closing) return false; return i != null && (core == null || File.Exists(Folders.CoreFile(i, core)) || await GetCore(i, core)); })) return null;
        if (e.Early) Tell(e.Name + " is still young. Some games run well, others don't start yet." + (e.Id == "xenia" ? " It shows its own note about piracy the first time. Close that with the mouse." : ""));
      }
      while (e.Runtime && !Runtime()) { int a = await Ask("One thing from Microsoft is missing", e.Name + " needs the Visual C++ runtime, which is free. Install it, then come back here.", "Open Microsoft's download", "Go on", "Cancel"); if (a == 0) Web("https://aka.ms/vs/17/release/vc_redist.x64.exe"); else if (a == 1) break; else return null; }
      for (Need need; (need = Firmware.Missing(i, core, g.system)) != null && (need.Must || !(g.anyway && i.id == "vita3k"));) { var a = await TellNeed(need, i, !need.Must); if (a == null) return null; if (a == false) { skipped = true; break; } }
      if (!Setup.Ready(i, g.Playing) && !await Wait("Getting " + g.title + " ready", "Azahar has to install this kind of file before it can start it. That makes a copy of the game in Azahar's own folder. Your file stays where it is. This is needed once.", i, t => Setup.MakeCopy(i, g.Playing, t))) return null;
      return Tuple.Create(i, core);
    }
    /// <summary>The user started this game without a file its emulator asks for.</summary>
    bool skipped;
    static bool Runtime() => new[] { "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" }.All(f => File.Exists(Path.Combine(Environment.SystemDirectory, f)));

    /// <summary>Shows what's being fetched before a game starts, with a way to stop. Downloads that were already going finish first.</summary>
    async Task<bool> Ready(Game g, Emulator e, string core, Func<Func<bool>, Task<bool>> get) {
      var c = core == null ? null : Emulators.GetCore(core); bool here = Emu(e.Id) != null; string what = here ? "the core " + c.Name + " (" + c.Licence + ") for RetroArch" : e.Name + " (" + e.Licence + ")" + (c == null ? "" : " and its core " + c.Name + " (" + c.Licence + ")");
      bool stopped = false, mine = false; Progress("Getting " + g.title + " ready", g.Console.Name + " games play in " + e.Name + ". Pulsar is getting " + what + " from its makers. It's free, and only needed once. The game starts by itself after this.", () => { stopped = true; if (mine) work?.Cancel(); }); // a download that was going before isn't this one's to stop
      try { while (work != null && !stopped) { sheetText.Text = "Waiting for " + workOn; await Task.Delay(150); } if (stopped || closing) return false; mine = true; Work(); return await get(() => stopped) && !stopped; } finally { EndProgress(); }
    }
    /// <summary>Shows a job an emulator does by itself, such as unpacking an update.</summary>
    async Task<bool> Wait(string title, string text, Installed i, Func<CancellationToken, Task> job) {
      if (!await Hold(i.id)) return false; var stop = waiting = new CancellationTokenSource(); Progress(title, text, stop.Cancel); sheetBar.IsIndeterminate = true; sheetText.Text = "This can take a few minutes"; try { await job(stop.Token); return true; } catch (OperationCanceledException) { return false; } finally { locked.Remove(i.id); waiting = null; EndProgress(); }
    }
    ProgressBar sheetBar; TextBlock sheetText; TaskCompletionSource<int> progress; Action showProgress; bool aside; /* a job an emulator is doing by itself */ CancellationTokenSource waiting;
    void EndProgress() { var p = progress; progress = null; showProgress = null; sheetBar = null; sheetText = null; if (p != null && sheet == p) CloseSheet(-1); }
    void Progress(string title, string text, Action stop) {
      var old = sheetBar; string said = sheetText?.Text; showProgress = () => Progress(title, text, stop); var p = new StackPanel { Margin = new Thickness(0, 18, 0, 0) }; sheetBar = new ProgressBar { Maximum = 1, Height = 6, BorderThickness = new Thickness(0), Foreground = Br("Signal"), Background = Br("Line") }; AutomationProperties.SetName(sheetBar, title); sheetText = T("Starting", "Note", 13, null, 0, 8, 0, 14); p.Children.Add(sheetBar); p.Children.Add(sheetText); var b = Bt("Stop", "Plain", () => CloseSheet(-1)); b.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(b);
      if (old != null) { sheetBar.IsIndeterminate = old.IsIndeterminate; sheetBar.Value = old.Value; sheetText.Text = said; } var t = Sheet(title, text, p, 520); progress = sheet; var bar = sheetBar; t.ContinueWith(_ => { if (sheetBar == bar && !aside) stop(); }, TaskScheduler.FromCurrentSynchronizationContext());
    }
    async void Ended(Process p, Installed i, int code) {
      minute.Stop(); long t = Awake() - since; Count(); if (skipped && t >= 60 && i.id == "vita3k") played.anyway = true; /* it works without, so don't ask again */ playing = null; played = null; p.Dispose(); Busy(null); Changed(); if (closing) return; if (after) { if (s.options.backups) await BackUp(i, true); Window.Close(); return; } if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal; if (!TestMode) Window.Activate(); Again();
      if (t < 10 && skipped) Tell(Emulators.Get(i.id).Name + " closed right away. It needs the file that's missing.", true); else if (t < 4 && code == 0) Tell(Emulators.Get(i.id).Name + " closed again at once. It may not be able to read this file.", true); else if (t < 10 && code != 0) Tell(Emulators.Get(i.id).Name + " closed right away (code " + code + "). Open it by itself from the Emulators page to see what's wrong.", true); if (s.options.backups) await BackUp(i, true);
    }
    /// <summary>Asks the emulator to close the way the X button does, so it can save first.</summary>
    void StopGame() { try { playing?.Refresh(); playing?.CloseMainWindow(); } catch (InvalidOperationException) { } }
    async Task BackUp(Installed i, bool auto) {
      if (!await Hold(i.id)) return; string name = Emulators.Get(i.id).Name, dir = BackupDir; var games = s.games.ToList(); int keep = s.options.keep;
      try { var b = await Task.Run(() => Saves.Make(i, games, dir, auto, keep)); if (!auto) { Tell(b == null ? name + " has no saves yet." : "Saves of " + name + " are backed up."); Again(); } } catch (Problem p) { Tell(p.Message, true); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Tell("That didn't work: " + x.Message, true); } finally { locked.Remove(i.id); }
    }

    /// <summary>Explains which file is missing and helps to put it in place. True after a file was added, false to start without it, null to stop.</summary>
    async Task<bool?> TellNeed(Need n, Installed i, bool start) {
      while (true) {
        var l = new List<string> { "Pick the file" }; if (n.Page != null) l.Add("Open Sony's page"); if (n.Folder != null) l.Add("Open the folder"); if (start) l.Add("Start anyway"); l.Add("Cancel"); int a = await Ask(n.Text, n.Help + (n.Page == null ? " Pulsar can't get this file for you." : ""), l.ToArray()); string what = a < 0 ? "Cancel" : l[a];
        if (what == "Cancel") return null; if (what == "Start anyway") return false; if (what == "Open Sony's page") { Web(n.Page); continue; } if (what == "Open the folder") { Folder(n.Folder); continue; }
        var f = PickFile(n.Update ? "Pick the update file from Sony" : "Pick the file from your own console", n.Update ? "System software|*.PUP|All files|*.*" : "All files|*.*"); if (f == null) continue; string name = Path.GetFileName(f), em = Emulators.Get(i.id).Name; if (n.Names.Length > 0 && !n.Names.Contains(name, StringComparer.OrdinalIgnoreCase)) { int k = n.Names.Length == 1 ? 0 : await Pick("What should it be called?", "The emulator looks for these names. Pick the one that matches your file.", n.Names); if (k < 0) continue; name = n.Names[k]; }
        try {
          if (n.Update) { if (!await Wait("Installing the system software", em + " is unpacking the file you picked.", i, t => Firmware.Put(i, n, f, name, t))) continue; } else { if (!await Hold(i.id)) return null; try { await Task.Run(() => Firmware.Put(i, n, f, name, CancellationToken.None)); } finally { locked.Remove(i.id); } }
          Tell(n.Update ? "The system software is in place." : name + " is in place."); Again(); return true;
        } catch (Problem p) { if (await Ask("That didn't work", p.Message, "Back", "Cancel") != 0) return null; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception) { if (await Ask("That didn't work", e.Message, "Back", "Cancel") != 0) return null; }
      }
    }
    void OpenEmulator(Installed i) { if (locked.Contains(i.id)) { Tell("Pulsar is still busy with " + Emulators.Get(i.id).Name + ". Try again when that's done."); return; } try { Process.Start(new ProcessStartInfo(i.exe) { WorkingDirectory = i.Dir, UseShellExecute = false })?.Dispose(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { Tell(Emulators.Get(i.id).Name + " didn't open: " + e.Message, true); } }
  }
}
