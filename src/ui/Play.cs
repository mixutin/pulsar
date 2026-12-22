using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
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
      try { Installer.Sweep(); await LookForEmulators(); if (s.folders.Count > 0) await ScanNow(false); await FetchCovers(); } catch (Exception e) when (!(e is OutOfMemoryException)) { Program.Log(e); Tell("Something went wrong while starting: " + e.Message, true); }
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
    async void Scan(bool tell) { try { await ScanNow(tell); await FetchCovers(); } catch (Exception e) when (!(e is OutOfMemoryException)) { Program.Log(e); Tell("The scan stopped: " + e.Message, true); } }
    async Task ScanNow(bool tell) {
      if (s.folders.Count == 0) { if (tell) Tell("Add a game folder first."); return; } scanning?.Cancel(); var me = scanning = new CancellationTokenSource(); var folders = s.folders.ToList(); var known = s.games.Select(g => g.Copy()).ToList(); var lists = new TitleLists(Path.Combine(data, "titles"), s.options.titles); var avoid = s.emulators.Select(i => i.Dir).Concat(new[] { EmulatorDir, data }).ToList(); var r = new ScanResult(); DateTime shown = DateTime.MinValue;
      Busy("Looking for games"); List<Game> l; try { l = await Task.Run(() => new Scanner(lists.For, avoid).Run(folders, known, r, (d, n) => { if ((DateTime.UtcNow - shown).TotalMilliseconds < 200) return; shown = DateTime.UtcNow; Window.Dispatcher.BeginInvoke(new Action(() => { if (scanning == me) Busy("Looking for games: " + n); })); }, me.Token)); } catch (OperationCanceledException) { return; }
      if (scanning != me) return; scanning = null; Busy(null); var now = s.games.ToDictionary(g => g.id); foreach (var g in l) if (now.TryGetValue(g.id, out var o)) { int disc = g.disc; if (o.ownSystem && o.system != g.system) g.full = null; Scanner.Keep(o, g); if (g.discs == null) g.disc = 0; o.Become(g); } s.games = l.Select(g => now.TryGetValue(g.id, out var o) ? o : g).ToList(); pictures.Clear(); Changed(); Again();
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
    void Work() { Busy(work == null ? null : workDone < 0 ? "Unpacking " + workOn : "Getting " + workOn + ": " + (int)(workDone * 100) + "%"); if (bar != null) { bar.IsIndeterminate = workDone < 0; bar.Value = Math.Max(0, workDone); } }
    ProgressBar bar;

    // ---- playing ----
    async void Play(Game g) { try { await PlayNow(g); } catch (Problem p) { Tell(p.Message, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { Program.Log(e); Tell("The game didn't start: " + e.Message, true); } }
    async Task PlayNow(Game g) {
      if (playing != null) { Tell("Close " + played.title + " first."); return; } if (g.Console == null) { Tell("Pick a console for this game first."); PickConsole(g); return; } if (!File.Exists(g.Playing)) { Tell("The file isn't there any more: " + g.Playing, true); return; }
      if (chain) { Tell("Wait for " + (workOn ?? "the other game") + " to finish first."); return; } Tuple<Installed, string> x; try { chain = true; x = await Prepare(g); } finally { chain = false; Next(); } if (x == null || playing != null) return; Installed i = x.Item1; string core = x.Item2, file = g.Playing; if (!await Hold(i.id)) return; Process p; try {
        if (playing != null) return; if (!i.There) { Tell(Emulators.Get(i.id).Name + " isn't there any more.", true); return; } if (g.discs != null && i.id == "retroarch" && g.disc == 0) file = Launcher.DiscList(g, Path.Combine(data, "discs")); var st = Launcher.Build(i, core, g.system, file, s.options.fullscreen);
        p = Process.Start(new ProcessStartInfo(st.Exe, st.Arguments) { WorkingDirectory = st.Folder, UseShellExecute = false }); playing = p; played = g; since = Awake(); had = g.seconds;
      } finally { locked.Remove(i.id); }
      g.plays++; g.last = DateTime.UtcNow.ToString("o"); Changed(); Space.Dive(); Busy("Playing " + g.title);
      // Written down every minute, so the time isn't lost when the PC goes off.
      minute = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) }; minute.Tick += (o, e) => { Count(); Changed(); }; minute.Start(); int code = await Task.Run(() => { p.WaitForExit(); try { return p.ExitCode; } catch (InvalidOperationException) { return 0; } }); Ended(p, i, code);
    }
    /// <summary>Gets the emulator and core the game needs, after asking. Null when the user doesn't want to or something is missing.</summary>
    async Task<Tuple<Installed, string>> Prepare(Game g) {
      string engine = Launcher.Engine(s, g), core = Emulators.EngineCore(engine); var e = Emulators.Get(Emulators.EngineEmulator(engine)); var i = Emu(engine);
      if (i == null) {
        if (!e.CanInstall) { int a = await Ask(g.Console.Name + " games play in " + e.Name, e.Note, "Open the official page", "Not now"); if (a == 0) Web(e.Home); return null; }
        if (await Ask(g.Console.Name + " games play in " + e.Name, e.Name + " is free (" + e.Licence + "). Pulsar downloads it from its makers and keeps it in its own folder." + (core == null ? "" : " It also gets the core " + Emulators.GetCore(core).Name + " (" + Emulators.GetCore(core).Licence + ")."), "Get it and play", "Not now") != 0 || !await Install(e)) return null; i = Emu(engine);
      } else if (core != null && !File.Exists(Folders.CoreFile(i, core))) { if (await Ask("One small download first", "RetroArch plays " + g.Console.Name + " with the core " + Emulators.GetCore(core).Name + " (" + Emulators.GetCore(core).Licence + "). Pulsar gets it from RetroArch's own server.", "Get it and play", "Not now") != 0) return null; }
      if (i == null || core != null && !File.Exists(Folders.CoreFile(i, core)) && !await GetCore(i, core)) return null; var need = Firmware.Missing(i, core, g.system); return need != null && !await TellNeed(need, i, true) ? null : Tuple.Create(i, core);
    }
    async void Ended(Process p, Installed i, int code) {
      minute.Stop(); long t = Awake() - since; Count(); playing = null; played = null; p.Dispose(); Busy(null); Changed(); if (closing) return; if (after) { if (s.options.backups) await BackUp(i, true); Window.Close(); return; } if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal; if (!TestMode) Window.Activate(); Again();
      if (t < 4 && code == 0) Tell(Emulators.Get(i.id).Name + " closed again at once. It may not be able to read this file.", true); else if (t < 10 && code != 0) Tell(Emulators.Get(i.id).Name + " closed right away (code " + code + "). Open it by itself from the Emulators page to see what's wrong.", true); if (s.options.backups) await BackUp(i, true);
    }
    /// <summary>Asks the emulator to close the way the X button does, so it can save first.</summary>
    void StopGame() { try { playing?.Refresh(); playing?.CloseMainWindow(); } catch (InvalidOperationException) { } }
    async Task BackUp(Installed i, bool auto) {
      if (!await Hold(i.id)) return; string name = Emulators.Get(i.id).Name, dir = BackupDir; var games = s.games.ToList(); int keep = s.options.keep;
      try { var b = await Task.Run(() => Saves.Make(i, games, dir, auto, keep)); if (!auto) { Tell(b == null ? name + " has no saves yet." : "Saves of " + name + " are backed up."); Again(); } } catch (Problem p) { Tell(p.Message, true); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { Tell("That didn't work: " + x.Message, true); } finally { locked.Remove(i.id); }
    }

    /// <summary>Explains which file is missing and helps to put it in place. True when the game can start.</summary>
    async Task<bool> TellNeed(Need n, Installed i, bool start) {
      var l = new List<string>(); if (n.Folder != null) { l.Add("Add the file"); l.Add("Open the folder"); } else l.Add("Open " + Emulators.Get(i.id).Name); if (start) l.Add("Start anyway"); l.Add("Cancel"); int a = await Ask(n.Text, n.Help + " Pulsar can't get this file for you.", l.ToArray()); string what = a < 0 ? "" : l[a];
      if (what == "Start anyway") return true; if (what == "Open the folder") Folder(n.Folder); else if (what.StartsWith("Open ")) OpenEmulator(i);
      else if (what == "Add the file") { var f = PickFile("Pick the BIOS file from your own console", "All files|*.*"); if (f == null) return false; string name = Path.GetFileName(f); if (n.Names.Length > 0 && !n.Names.Contains(name, StringComparer.OrdinalIgnoreCase)) { int k = n.Names.Length == 1 ? 0 : await Pick("What should it be called?", "The emulator looks for these names. Pick the one that matches your file.", n.Names); if (k < 0) return false; name = n.Names[k]; } var to = Path.Combine(n.Folder, name); try { Directory.CreateDirectory(n.Folder); if (File.Exists(to)) { Tell("There's already a file called " + name + " there.", true); return false; } File.Copy(f, to); Tell(name + " is in place."); Again(); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Tell("Couldn't copy the file: " + e.Message, true); } }
      return false;
    }
    void OpenEmulator(Installed i) { if (locked.Contains(i.id)) { Tell("Pulsar is still busy with " + Emulators.Get(i.id).Name + ". Try again when that's done."); return; } try { Process.Start(new ProcessStartInfo(i.exe) { WorkingDirectory = i.Dir, UseShellExecute = false })?.Dispose(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { Tell(Emulators.Get(i.id).Name + " didn't open: " + e.Message, true); } }
  }
}
