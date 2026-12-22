using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Pulsar {
  /// <summary>Where an emulator keeps its things. Reads its settings, never changes them.</summary>
  public static class Folders {
    static string Special(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
    static string Docs(string x) => Path.Combine(Special(Environment.SpecialFolder.MyDocuments), x);
    static bool Has(Installed i, params string[] names) => names.Any(n => File.Exists(Path.Combine(i.Dir, n)));
    /// <summary>The folder with settings, saves and BIOS files.</summary>
    public static string User(Installed i) {
      switch (i.id) {
        case "dolphin": return Has(i, "portable.txt") ? Path.Combine(i.Dir, "User") : new[] { Docs("Dolphin Emulator"), Path.Combine(Special(Environment.SpecialFolder.ApplicationData), "Dolphin Emulator") }.FirstOrDefault(Directory.Exists) ?? Path.Combine(Special(Environment.SpecialFolder.ApplicationData), "Dolphin Emulator");
        case "pcsx2": return Has(i, "portable.txt", "portable.ini") ? i.Dir : Docs("PCSX2");
        case "duckstation": return Has(i, "portable.txt") ? i.Dir : new[] { Path.Combine(Special(Environment.SpecialFolder.LocalApplicationData), "DuckStation"), Docs("DuckStation") }.FirstOrDefault(Directory.Exists) ?? Path.Combine(Special(Environment.SpecialFolder.LocalApplicationData), "DuckStation");
        case "ppsspp": return Has(i, "installed.txt") ? Docs("PPSSPP") : Path.Combine(i.Dir, "memstick");
        case "xemu": return Has(i, "xemu.toml") ? i.Dir : Path.Combine(Special(Environment.SpecialFolder.ApplicationData), @"xemu\xemu");
        default: return i.Dir;
      }
    }
    static readonly Regex Line = new Regex(@"^\s*([\w.]+)\s*=\s*[""']?(.*?)[""']?\s*$");
    /// <summary>One value from a settings file with lines like name = "value".</summary>
    public static string Setting(string file, string name) {
      try { if (File.Exists(file)) foreach (var l in File.ReadLines(file)) { var m = Line.Match(l); if (m.Success && m.Groups[1].Value == name) return m.Groups[2].Value; } } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
      return null;
    }
    /// <summary>One of RetroArch's folders. A leading colon means its own folder.</summary>
    public static string Retro(Installed i, string setting, string usual) {
      string v = Setting(Path.Combine(i.Dir, "retroarch.cfg"), setting); if (string.IsNullOrEmpty(v) || v == "default") return Path.Combine(i.Dir, usual);
      try { return v.StartsWith(":") ? Path.Combine(i.Dir, v.Substring(1).TrimStart('\\', '/')) : Path.GetFullPath(Path.Combine(i.Dir, Environment.ExpandEnvironmentVariables(v))); } catch (Exception e) when (e is ArgumentException || e is NotSupportedException) { return Path.Combine(i.Dir, usual); }
    }
    public static string CoreFile(Installed i, string core) => Path.Combine(Retro(i, "libretro_directory", "cores"), core + "_libretro.dll");
  }

  /// <summary>A file from the user's own console that an emulator can't do without.</summary>
  public class Need { public string Text, Folder, Help; public string[] Names = new string[0]; }

  public static class Firmware {
    /// <summary>What is still missing before this console can run in this emulator. Null when it's ready.</summary>
    public static Need Missing(Installed i, string core, string system) {
      switch (i.id) {
        case "pcsx2": { var d = Path.Combine(Folders.User(i), "bios"); return Any(d, f => f.Length >= 4 << 20 && f.Length <= 8 << 20) ? null : N("PCSX2 needs the BIOS of a PlayStation 2.", d, "Copy it from your own console, then add the file here. It's usually about 4 MB and ends in .bin or .rom0."); }
        case "duckstation": { var d = Path.Combine(Folders.User(i), "bios"); return Any(d, f => f.Length == 512 << 10 || f.Length == 4 << 20) ? null : N("DuckStation needs the BIOS of a PlayStation.", d, "Copy it from your own console, then add the file here. It's usually 512 KB."); }
        case "rpcs3": return File.Exists(Path.Combine(i.Dir, @"dev_flash\sys\external\libsre.sprx")) || Any(Path.Combine(i.Dir, @"dev_flash\sys\external"), f => true) ? null : N("RPCS3 needs the PlayStation 3 system software.", null, "Get the update file PS3UPDAT.PUP that Sony offers for the console. Then open RPCS3 and choose File, Install Firmware.");
        case "xemu": {
          string t = Path.Combine(Folders.User(i), "xemu.toml"); var gone = new[] { new[] { "bootrom_path", "the MCPX boot ROM" }, new[] { "flashrom_path", "the flash BIOS" }, new[] { "hdd_path", "a hard disk image" } }.Where(x => { var v = Folders.Setting(t, x[0]); return string.IsNullOrEmpty(v) || !File.Exists(Path.IsPathRooted(v) ? v : Path.Combine(i.Dir, v)); }).Select(x => x[1]).ToArray();
          return gone.Length == 0 ? null : N("xemu still needs " + Join(gone) + ".", null, "These come from your own Xbox. Open xemu and pick the files under Machine, Settings, System.");
        }
        case "retroarch": return Retro(i, core, system);
      }
      return null;
    }
    static Need Retro(Installed i, string core, string system) {
      var d = Folders.Retro(i, "system_directory", "system"); string[] any; string what;
      if (system == "segacd") { any = new[] { "bios_CD_U.bin", "bios_CD_E.bin", "bios_CD_J.bin" }; what = "Mega-CD"; }
      else if (system == "saturn") { any = new[] { "mpr-17933.bin", "sega_101.bin" }; what = "Saturn"; }
      else if (system == "pcecd") { any = new[] { "syscard3.pce" }; what = "PC Engine CD"; }
      else if (system == "fds") { any = new[] { "disksys.rom" }; what = "Famicom Disk System"; }
      else if (system == "psx" && core == "swanstation") { any = new[] { "scph5501.bin", "scph5500.bin", "scph5502.bin", "psxonpsp660.bin", "ps1_rom.bin" }; what = "PlayStation"; }
      else return null;
      if (any.Any(n => File.Exists(Path.Combine(d, n)))) return null;
      var r = N(what + " games need the BIOS of the console.", d, "Copy it from your own console and name it " + (any.Length == 1 ? any[0] : string.Join(" or ", any.Take(3))) + (any.Length > 1 ? ", to match the region of your games." : ".")); r.Names = any; return r;
    }
    static Need N(string text, string folder, string help) => new Need { Text = text, Folder = folder, Help = help };
    static string Join(string[] x) => x.Length == 1 ? x[0] : string.Join(", ", x.Take(x.Length - 1)) + " and " + x.Last();
    static bool Any(string dir, Func<FileInfo, bool> ok) { try { return Directory.Exists(dir) && new DirectoryInfo(dir).EnumerateFiles().Any(ok); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; } }
  }

  /// <summary>How a game is started: the program, its words, and what's missing.</summary>
  public class Start { public string Exe, Arguments, Folder; }

  public static class Launcher {
    /// <summary>The way Windows programs read quotes and backslashes.</summary>
    public static string Quote(string a) {
      if (a != "" && a.All(c => !char.IsWhiteSpace(c) && c != '"')) return a; var s = new StringBuilder("\""); int back = 0;
      foreach (char c in a) { if (c == '\\') { back++; continue; } s.Append('\\', c == '"' ? back * 2 + 1 : back).Append(c); back = 0; }
      return s.Append('\\', back * 2).Append('"').ToString();
    }
    static readonly HashSet<string> Zips = new HashSet<string> { "retroarch", "mgba", "melonds" };
    public static Start Build(Installed i, string core, string system, string file, bool full) {
      string ext = Detect.Ext(file); if ((ext == "zip" || ext == "7z") && (!Zips.Contains(i.id) || Systems.Get(system)?.Disc == true)) throw new Problem(Emulators.Get(i.id).Name + " can't open packed games. Unpack this file first, then scan again.");
      var a = new List<string>();
      switch (i.id) {
        case "retroarch": if (core == null) throw new Problem("Pick a core for this game first."); a.Add("-L"); a.Add(Folders.CoreFile(i, core)); if (full) a.Add("-f"); a.Add(file); break;
        case "dolphin": a.Add("-b"); a.Add("-C"); a.Add("Dolphin.Interface.ConfirmStop=False"); if (full) { a.Add("-C"); a.Add("Dolphin.Display.Fullscreen=True"); } a.Add("-e"); a.Add(file); break;
        case "pcsx2": case "duckstation": a.Add("-batch"); a.Add(full ? "-fullscreen" : "-nofullscreen"); a.Add("--"); a.Add(file); break;
        case "ppsspp": if (full) a.Add("--fullscreen"); a.Add("--pause-menu-exit"); a.Add(file); break;
        case "melonds": case "mgba": if (full) a.Add("-f"); a.Add(file); break;
        case "flycast": if (full) { a.Add("-config"); a.Add("window:fullscreen=yes"); } a.Add(file); break;
        case "rpcs3": a.Add("--no-gui"); if (full) a.Add("--fullscreen"); a.Add(file); break;
        case "xemu": if (full) a.Add("-full-screen"); a.Add("-dvd_path"); a.Add(file); break;
        default: throw new Problem("Pulsar doesn't know how to start this emulator.");
      }
      return new Start { Exe = i.exe, Arguments = string.Join(" ", a.Select(Quote)), Folder = i.Dir };
    }
    /// <summary>What plays a game: its own choice, then the console's, then the first emulator that's here.</summary>
    public static string Engine(State s, Game g) {
      var sys = g.Console; if (sys == null) return null; bool here(string e) => s.emulators.Any(i => i.id == Emulators.EngineEmulator(e) && i.There);
      if (g.engine != null && sys.Engines.Contains(g.engine)) return g.engine; if (s.engines.TryGetValue(sys.Id, out var c) && sys.Engines.Contains(c)) return c;
      return sys.Engines.FirstOrDefault(here) ?? sys.Engines.FirstOrDefault(e => Emulators.Get(Emulators.EngineEmulator(e)).CanInstall) ?? sys.Engines[0];
    }
    /// <summary>RetroArch swaps discs from a list file. It's kept with the app's own data.</summary>
    public static string DiscList(Game g, string dir) {
      Directory.CreateDirectory(dir); var f = Path.Combine(dir, g.id + ".m3u"); File.WriteAllLines(f, g.discs, new UTF8Encoding(false)); return f;
    }
    public static bool Running(Installed i) {
      foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(i.exe))) using (p) { try { if (string.Equals(p.MainModule.FileName, i.exe, StringComparison.OrdinalIgnoreCase)) return true; } catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { } }
      return false;
    }
  }

  /// <summary>Looks for emulators that are already on the PC, in the places people keep them.</summary>
  public static class Finder {
    static readonly Dictionary<string, string> names = Emulators.All.SelectMany(e => e.Exes.Select(x => new { x, e.Id })).ToDictionary(x => x.x, x => x.Id, StringComparer.OrdinalIgnoreCase);
    static readonly Regex likely = new Regex("retroarch|dolphin|pcsx2|duckstation|ppsspp|melonds|mgba|flycast|rpcs3|xemu|emu|emulator|roms|games|retro|playnite", RegexOptions.IgnoreCase);
    public static List<Installed> All(IEnumerable<string> extra = null) {
      var r = new Dictionary<string, Installed>(StringComparer.OrdinalIgnoreCase); void take(string f) { if (f != null && names.TryGetValue(Path.GetFileName(f), out var id) && File.Exists(f) && !r.ContainsKey(f)) r[f] = new Installed { id = id, exe = Path.GetFullPath(f), version = Version(id, f) }; }
      foreach (var l in Shortcuts()) take(l); foreach (var d in Uninstall()) Walk(d, 1, take, true);
      string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      var places = new List<string> { home, Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop"), Path.Combine(home, "Documents"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), local, Path.Combine(local, "Programs"), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Path.Combine(home, @"scoop\apps"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Steam\steamapps\common") };
      foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)) places.Add(d.RootDirectory.FullName);
      foreach (var p in places.Distinct(StringComparer.OrdinalIgnoreCase)) Walk(p, 3, take, false); foreach (var p in extra ?? new string[0]) Walk(p, 3, take, true);
      return r.Values.ToList();
    }
    /// <summary>Only goes into folders that sound like emulators, so a whole disk takes a second and not minutes.</summary>
    static void Walk(string dir, int depth, Action<string> take, bool all) {
      try {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return; foreach (var f in Directory.EnumerateFiles(dir, "*.exe")) take(f); if (depth == 0) return;
        foreach (var s in Directory.EnumerateDirectories(dir)) { if ((all || likely.IsMatch(Path.GetFileName(s))) && (File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0) Walk(s, depth - 1, take, true); }
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException) { }
    }
    static IEnumerable<string> Shortcuts() {
      var r = new List<string>(); try {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach (var d in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu }) {
          var dir = Environment.GetFolderPath(d); if (!Directory.Exists(dir)) continue; bool menu = d == Environment.SpecialFolder.StartMenu || d == Environment.SpecialFolder.CommonStartMenu;
          foreach (var l in Links(dir, menu ? 4 : 1)) try { r.Add((string)shell.CreateShortcut(l).TargetPath); } catch (Exception e) when (e is System.Runtime.InteropServices.COMException || e is UnauthorizedAccessException) { }
        }
      } catch (Exception e) when (e is System.Runtime.InteropServices.COMException || e is ArgumentNullException || e is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
      return r;
    }
    static IEnumerable<string> Links(string dir, int depth) {
      var r = new List<string>(); try { r.AddRange(Directory.GetFiles(dir, "*.lnk")); if (depth > 0) foreach (var s in Directory.GetDirectories(dir)) if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0) r.AddRange(Links(s, depth - 1)); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
      return r;
    }
    static IEnumerable<string> Uninstall() {
      var r = new List<string>(); foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser }) foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 }) try {
        using (var b = RegistryKey.OpenBaseKey(hive, view)) using (var k = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")) foreach (var n in k?.GetSubKeyNames() ?? new string[0]) using (var x = k.OpenSubKey(n)) {
          var name = x?.GetValue("DisplayName") as string; if (name == null || !likely.IsMatch(name)) continue; var at = x.GetValue("InstallLocation") as string; if (string.IsNullOrEmpty(at)) at = Path.GetDirectoryName(((x.GetValue("DisplayIcon") as string) ?? "").Split(',')[0].Trim('"')); if (!string.IsNullOrEmpty(at)) r.Add(at.Trim('"'));
        }
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException || e is ArgumentException) { }
      return r;
    }
    public static string Version(string id, string exe) {
      try { var m = Regex.Match(Path.GetFileName(Path.GetDirectoryName(exe)), @"v?(\d+\.\d+[\d.]*(?:-\d+)?)"); var v = FileVersionInfo.GetVersionInfo(exe).FileVersion; if (!string.IsNullOrWhiteSpace(v) && !v.StartsWith("0.0.0")) return Regex.Replace(v.Trim().TrimStart('v'), @"(\.0)+\z", ""); return m.Success ? m.Groups[1].Value : ""; } catch (Exception e) when (e is IOException || e is ArgumentException) { return ""; }
    }
  }
}
