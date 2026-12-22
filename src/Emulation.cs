using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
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
        case "cemu": return Directory.Exists(Path.Combine(i.Dir, "portable")) ? Path.Combine(i.Dir, "portable") : Has(i, "settings.xml") ? i.Dir : Path.Combine(Special(Environment.SpecialFolder.ApplicationData), "Cemu");
        case "azahar": return Own(i, "user", "Azahar");
        case "xenia": return Has(i, "portable.txt") ? i.Dir : Docs("Xenia");
        case "vita3k": return Own(i, "portable", @"Vita3K\Vita3K");
        case "shadps4": return Own(i, "user", "shadPS4");
        default: return i.Dir;
      }
    }
    static string Own(Installed i, string inside, string otherwise) { var d = Path.Combine(i.Dir, inside); return Directory.Exists(d) ? d : Path.Combine(Special(Environment.SpecialFolder.ApplicationData), otherwise); }
    /// <summary>Where Vita3K keeps what would be on the console.</summary>
    public static string Vita(Installed i) {
      var u = User(i); if (Path.GetFileName(u) != "portable") foreach (var c in new[] { Path.Combine(u, "config.yml"), Path.Combine(i.Dir, "config.yml") }) try { if (!File.Exists(c)) continue; var m = Regex.Match(File.ReadAllText(c), @"^pref-path:[ \t]*(?:""([^""\r\n]*)""|'((?:[^'\r\n]|'')*)'|([^\r\n#]+))", RegexOptions.Multiline); string p = !m.Success ? "" : m.Groups[1].Success ? m.Groups[1].Value.Replace(@"\\", @"\") : m.Groups[2].Success ? m.Groups[2].Value.Replace("''", "'") : m.Groups[3].Value; p = p.Trim().Replace('/', '\\'); if (p != "" && Path.IsPathRooted(p) && Directory.Exists(p)) return p; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { } // somewhere else, chosen in its own settings
      var f = Path.Combine(u, "fs"); return Directory.Exists(f) || Path.GetFileName(u) == "portable" ? f : u;
    }
    /// <summary>Cemu's copy of the console's own disk.</summary>
    public static string Mlc(Installed i) { string u = User(i), v = null; try { var m = Regex.Match(File.ReadAllText(Path.Combine(u, "settings.xml")), "<mlc_path>([^<]+)</mlc_path>"); if (m.Success) v = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value.Trim()); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } return string.IsNullOrEmpty(v) ? Path.Combine(u, "mlc01") : v; }
    /// <summary>Games that live inside an emulator, because its console installs them.</summary>
    public static string Games(Installed i) => i.id == "rpcs3" ? Path.Combine(i.Dir, @"dev_hdd0\game") : i.id == "vita3k" ? Path.Combine(Vita(i), @"ux0\app") : i.id == "cemu" ? Path.Combine(Mlc(i), @"usr\title\00050000") : null;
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
  public class Need {
    public string Text, Folder, Help; public string[] Names = new string[0];
    /// <summary>The console maker's own page, for files it gives away.</summary>
    public string Page;
    /// <summary>An update file that the emulator unpacks by itself.</summary>
    public bool Update;
    /// <summary>Nothing starts without it, not even homebrew.</summary>
    public bool Must;
    /// <summary>The emulator keeps the file where it is and only remembers the place, under this name.</summary>
    public string Setting;
  }

  public static class Firmware {
    /// <summary>What is still missing before this console can run in this emulator. Null when it's ready.</summary>
    public static Need Missing(Installed i, string core, string system) {
      switch (i.id) {
        case "pcsx2": { var d = Path.Combine(Folders.User(i), "bios"); return Any(d, f => f.Length >= 4 << 20 && f.Length <= 8 << 20) ? null : N("PCSX2 needs the BIOS of a PlayStation 2.", d, "Copy it from your own console, then add the file here. It's usually about 4 MB and ends in .bin or .rom0."); }
        case "duckstation": { var d = Path.Combine(Folders.User(i), "bios"); return Any(d, f => f.Length == 512 << 10 || f.Length == 4 << 20) ? null : N("DuckStation needs the BIOS of a PlayStation.", d, "Copy it from your own console, then add the file here. It's usually 512 KB."); }
        case "rpcs3": return Any(Path.Combine(i.Dir, @"dev_flash\sys\external"), f => true) && !Setup.Half(i, "firmware") ? null : new Need { Text = "RPCS3 needs the PlayStation 3 system software.", Update = true, Must = true, Page = "https://www.playstation.com/en-us/support/hardware/ps3/system-software/", Help = "Sony gives it away on its own site, for updating the console. Download PS3UPDAT.PUP there, then pick it here. This is needed once." };
        case "vita3k": return Any(Path.Combine(Folders.Vita(i), @"vs0\sys\external"), f => true) && !Setup.Half(i, "firmware") ? null : new Need { Text = "Vita3K needs the PS Vita system software.", Update = true, Page = "https://www.playstation.com/en-us/support/hardware/psvita/system-software/", Help = "Sony gives it away on its own site, for updating the console. Download the file ending in .PUP there, then pick it here. This is needed once. Small homebrew often runs without it." };
        case "xemu": {
          string t = Path.Combine(Folders.User(i), "xemu.toml"); var gone = new[] { new[] { "bootrom_path", "the MCPX boot ROM", "It's 512 bytes and usually ends in .bin." }, new[] { "flashrom_path", "the BIOS", "It's 256 KB or 1 MB and usually ends in .bin." }, new[] { "hdd_path", "a hard disk image", "It ends in .qcow2 or .img, and games save into it, so pick a copy if you want to keep yours as it is. xemu's makers offer an empty one on their site." } }.Where(x => { var v = Folders.Setting(t, x[0]); return string.IsNullOrEmpty(v) || !File.Exists(Path.IsPathRooted(v) ? v : Path.Combine(i.Dir, v)); }).ToArray();
          return gone.Length == 0 ? null : new Need { Text = "xemu needs " + gone[0][1] + " of an Xbox.", Setting = gone[0][0], Help = "Copy it from your own console, then pick it here. " + gone[0][2] + (gone.Length > 1 ? " After this one, xemu needs " + (gone.Length == 2 ? "one more file." : "two more files.") : "") };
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
    /// <summary>What to say about a game that is still encrypted.</summary>
    public static string Locked(string system, string emulator) => emulator + " can't read it like this, and Pulsar doesn't help to open encrypted games. " + (system == "wiiu" ? "It only works if " + emulator + " already has this disc's own key from your console. A copy made as a folder or a .wua file from your own console works as it is." : "A decrypted copy made with your own console works.");
    /// <summary>Puts the file the user picked where the emulator looks for it. Says no when it clearly is something else.</summary>
    public static async Task Put(Installed i, Need n, string file, string name, CancellationToken stop) {
      string em = Emulators.Get(i.id).Name; if (n.Update) {
        using (var f = Newer.Open(file)) if (Encoding.ASCII.GetString(Newer.Bytes(f, 0, 5)) != "SCEUF") throw new Problem("That isn't a system software file from Sony. Its name ends in .PUP.");
        Setup.Note(i, "firmware", "unfinished"); var began = DateTime.UtcNow; var r = await Setup.Run(i, i.id == "rpcs3" ? new[] { "--headless", "--installfw", file } : new[] { "--firmware", file }, stop).ConfigureAwait(false); if (i.id == "vita3k" || r.Item1 == 0 || Logged(i, began)) Setup.Note(i, "firmware", null); if (Missing(i, null, null) != null) throw new Problem(em + " couldn't install this file" + (r.Item1 == 0 ? "" : " (code " + r.Item1 + ")") + ". Check that it's the one for this console, and that the download is complete."); return;
      }
      if (n.Setting != null) { long size = new FileInfo(file).Length; if (n.Setting == "bootrom_path" && size != 512 || n.Setting == "flashrom_path" && size != 256 << 10 && size != 512 << 10 && size != 1 << 20 || n.Setting == "hdd_path" && size < 1 << 16) throw new Problem("That can't be the right file. " + n.Help.Split(new[] { ". " }, StringSplitOptions.None)[1].TrimEnd('.') + "."); if (Launcher.Running(i)) throw new Problem("Close xemu first, then try again. It would forget the file."); Setup.Toml(Path.Combine(Folders.User(i), "xemu.toml"), "sys.files", n.Setting, file); return; }
      var to = Path.Combine(n.Folder, name); Directory.CreateDirectory(n.Folder); if (File.Exists(to)) throw new Problem("There's already a file called " + name + " there."); File.Copy(file, to); if (n.Names.Length == 0 && Missing(i, null, null) != null) { File.Delete(to); throw new Problem("That can't be the right file. " + n.Help.Split(new[] { ". " }, StringSplitOptions.None).Last()); }
    }
    /// <summary>RPCS3 installs everything and then falls over while closing, so its exit code says nothing. Its log does.</summary>
    static bool Logged(Installed i, DateTime since) { foreach (var f in new[] { Path.Combine(i.Dir, @"log\RPCS3.log"), Path.Combine(i.Dir, "RPCS3.log") }) try { if (!File.Exists(f) || File.GetLastWriteTimeUtc(f) < since.AddSeconds(-2)) continue; using (var s = Newer.Open(f)) using (var t = new StreamReader(s)) for (string line; (line = t.ReadLine()) != null;) if (line.Contains("Successfully installed PS3 firmware")) return true; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } return false; }
    static bool Any(string dir, Func<FileInfo, bool> ok) { try { return Directory.Exists(dir) && new DirectoryInfo(dir).EnumerateFiles().Any(ok); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; } }
  }

  /// <summary>Lets an emulator do a job by itself, without a window, before a game starts.</summary>
  public static class Setup {
    public static async Task<Tuple<int, string>> Run(Installed i, IEnumerable<string> words, CancellationToken stop) {
      using (var p = Process.Start(new ProcessStartInfo(i.exe, string.Join(" ", words.Select(Launcher.Quote))) { WorkingDirectory = i.Dir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })) {
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync(); while (!p.HasExited) { if (stop.IsCancellationRequested) { try { p.Kill(); p.WaitForExit(3000); } catch (Exception x) when (x is InvalidOperationException || x is System.ComponentModel.Win32Exception) { } stop.ThrowIfCancellationRequested(); } await Task.Delay(150).ConfigureAwait(false); }
        return Tuple.Create(p.ExitCode, ((await o.ConfigureAwait(false)) + "\n" + await e.ConfigureAwait(false)).Trim());
      }
    }
    /// <summary>Sets one value in a .toml file and leaves the rest as it is.</summary>
    public static void Toml(string file, string section, string name, string value) {
      var l = File.Exists(file) ? File.ReadAllLines(file).ToList() : new List<string>(); string line = name + " = \"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; int at = l.FindIndex(x => x.Trim() == "[" + section + "]"); if (at < 0) { if (l.Count > 0) l.Add(""); l.Add("[" + section + "]"); l.Add(line); }
      else { int end = l.FindIndex(at + 1, x => x.TrimStart().StartsWith("[")); if (end < 0) end = l.Count; int k = l.FindIndex(at + 1, end - at - 1, x => Regex.IsMatch(x, @"\A\s*" + Regex.Escape(name) + @"\s*=")); if (k < 0) l.Insert(at + 1, line); else l[k] = line; }
      Directory.CreateDirectory(Path.GetDirectoryName(file)); var part = file + ".part"; File.WriteAllLines(part, l, new UTF8Encoding(false)); if (File.Exists(file)) File.Replace(part, file, null); else File.Move(part, file);
    }
    /// <summary>Small notes about what it was told to install. A job that was stopped halfway leaves files that look finished, so the note is written first and only signed off at the end.</summary>
    static string NoteFile(Installed i, string key) { using (var h = System.Security.Cryptography.SHA256.Create()) return Path.Combine(Notes ?? Path.Combine(i.Dir, "pulsar-notes"), i.id + "-" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(i.Dir.ToLowerInvariant())), 0, 6).Replace("-", "").ToLowerInvariant(), key + ".txt"); }
    /// <summary>The app keeps them with its own data, because some emulators are in folders that only an administrator can write to.</summary>
    public static string Notes;
    public static void Note(Installed i, string key, string text) { var f = NoteFile(i, key); if (text == null) { File.Delete(f); return; } Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, text); }
    static string Read(Installed i, string key) { try { var f = NoteFile(i, key); return File.Exists(f) ? File.ReadAllText(f) : null; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; } }
    public static bool Half(Installed i, string key) => Read(i, key) == "unfinished";
    static string Mark(string file) { var f = new FileInfo(file); return f.Length + "|" + f.LastWriteTimeUtc.Ticks; }
    static string Key(Installed i, string file) => i.id == "azahar" ? Newer.Cia(file)?.Title.ToString("x16") ?? "none" : Detect.Look(file).Id ?? "none";
    /// <summary>True when what the emulator has installed came from this very file. Without a note the user did it, and that's fine too.</summary>
    public static bool Same(Installed i, string file) { var n = Read(i, Key(i, file)); return n == null || n == Mark(file); }
    /// <summary>Vita3K installs a .vpk while it starts it.</summary>
    public static void Started(Installed i, string file) { if (i.id != "vita3k" || Detect.Ext(file) == "bin") return; try { var k = Key(i, file); if (Read(i, k) != null || !File.Exists(Path.Combine(Folders.Vita(i), @"ux0\app", k, "eboot.bin"))) Note(i, k, Mark(file)); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }
    public static bool Ready(Installed i, string file) { var c = Copy(i, file); return c == null || File.Exists(c) && Same(i, file); }
    /// <summary>A .cia has to be installed before it can start. This is where Azahar puts it, or null for files that start as they are.</summary>
    public static string Copy(Installed i, string file) {
      if (i.id != "azahar" || Detect.Ext(file) != "cia") return null; var c = Newer.Cia(file); if (c == null) return null; string zero = new string('0', 32); return Path.Combine(Folders.User(i), "sdmc", "Nintendo 3DS", zero, zero, "title", (c.Title >> 32).ToString("x8"), (c.Title & 0xFFFFFFFF).ToString("x8"), "content", c.First.ToString("x8") + ".app");
    }
    public static async Task MakeCopy(Installed i, string file, CancellationToken stop) { string key = Key(i, file); Note(i, key, "unfinished"); var r = await Run(i, new[] { "-i", file }, stop).ConfigureAwait(false); if (r.Item1 == 0) Note(i, key, Mark(file)); if (r.Item1 != 0 || !File.Exists(Copy(i, file) ?? "")) throw new Problem("Azahar couldn't install this game" + (r.Item1 == 0 ? "." : " (code " + r.Item1 + ").") + " It may be encrypted or damaged."); }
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
    static readonly HashSet<string> Zips = new HashSet<string> { "retroarch", "mgba", "melonds" }; // the only ones that open packed cartridges
    public static Start Build(Installed i, string core, string system, string file, bool full) {
      string ext = Detect.Ext(file); if ((ext == "zip" || ext == "7z") && !(i.id == "vita3k" && ext == "zip") && (!Zips.Contains(i.id) || Systems.Get(system)?.Disc == true)) throw new Problem(Emulators.Get(i.id).Name + " can't open packed games. Unpack this file first, then scan again.");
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
        case "cemu": if (full) a.Add("-f"); a.Add("-g"); a.Add(file); break;
        case "azahar": if (full) a.Add("-f"); a.Add(Setup.Copy(i, file) ?? file); break;
        case "xenia": a.Add("--fullscreen=" + (full ? "true" : "false")); a.Add("--discord=false"); a.Add(file); break;
        case "vita3k": {
          a.Add("--frontend"); a.Add("sdl"); if (full) a.Add("-F"); string app = Path.Combine(Folders.Vita(i), @"ux0\app"), dir = Path.GetDirectoryName(file), id = Scanner.Under(file, app) ? Path.GetFileName(dir) : ext == "bin" ? Whole.Look(dir)?.Found.Id : Detect.Look(file).Id; // it makes its own copy the first time
          if (id != null && File.Exists(Path.Combine(app, id, "eboot.bin")) && (ext == "bin" || Setup.Same(i, file))) { a.Add("-r"); a.Add(id); } else a.Add(ext == "bin" ? dir : file); break;
        }
        case "shadps4": a.Add("-g"); a.Add(file); a.Add("-f"); a.Add(full ? "true" : "false"); break;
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
    static readonly Regex likely = new Regex("retroarch|dolphin|pcsx2|duckstation|ppsspp|melonds|mgba|flycast|rpcs3|xemu|cemu|azahar|xenia|vita3k|shadps4|emu|emulator|roms|games|retro|playnite", RegexOptions.IgnoreCase);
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
