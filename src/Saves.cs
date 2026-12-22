using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Pulsar {
  /// <summary>Finds, copies and brings back save files. A backup is a plain zip that opens anywhere.</summary>
  public static class Saves {
    /// <summary>One place with saves: a folder, or the files next to a game.</summary>
    class Place { public string Name, Dir; public Func<string, bool> Only = f => true; public bool Deep = true; }
    static readonly Regex Beside = new Regex(@"\A\.(sav|srm|sa[1-9]|ss[0-9]|ml[1-9]|mln)\z", RegexOptions.IgnoreCase);

    static IEnumerable<Place> Places(Installed i, IEnumerable<Game> games) {
      string u = Folders.User(i); Place p(string name, string dir) => new Place { Name = name, Dir = dir };
      switch (i.id) {
        case "retroarch": yield return p("saves", Folders.Retro(i, "savefile_directory", "saves")); yield return p("states", Folders.Retro(i, "savestate_directory", "states")); break;
        case "dolphin": yield return p("GC", Path.Combine(u, "GC")); yield return p("Wii", Path.Combine(u, @"Wii\title")); yield return p("StateSaves", Path.Combine(u, "StateSaves")); break;
        case "pcsx2": yield return p("memcards", Path.Combine(u, "memcards")); yield return p("sstates", Path.Combine(u, "sstates")); break;
        case "duckstation": yield return p("memcards", Path.Combine(u, "memcards")); yield return p("savestates", Path.Combine(u, "savestates")); break;
        case "ppsspp": yield return p("SAVEDATA", Path.Combine(u, @"PSP\SAVEDATA")); yield return p("PPSSPP_STATE", Path.Combine(u, @"PSP\PPSSPP_STATE")); break;
        case "rpcs3": yield return p("savedata", Path.Combine(i.Dir, @"dev_hdd0\home\00000001\savedata")); yield return p("trophy", Path.Combine(i.Dir, @"dev_hdd0\home\00000001\trophy")); yield return p("savestates", Path.Combine(i.Dir, "savestates")); break;
        case "flycast": yield return new Place { Name = "data", Dir = Path.Combine(i.Dir, "data"), Deep = false, Only = f => Regex.IsMatch(Path.GetFileName(f), @"vmu_save|\.state|nvmem", RegexOptions.IgnoreCase) }; break;
        case "xemu": { var h = Folders.Setting(Path.Combine(u, "xemu.toml"), "hdd_path"); if (!string.IsNullOrEmpty(h) && Path.IsPathRooted(h)) yield return new Place { Name = "hdd", Dir = Path.GetDirectoryName(h), Deep = false, Only = f => string.Equals(f, h, StringComparison.OrdinalIgnoreCase) }; break; }
        case "cemu": yield return p("save", Path.Combine(Folders.Mlc(i), @"usr\save")); break;
        case "azahar": yield return new Place { Name = "sdmc", Dir = Path.Combine(u, @"sdmc\Nintendo 3DS"), Only = f => Regex.IsMatch(f.Substring(u.Length), @"\\(data|extdata)\\", RegexOptions.IgnoreCase) }; yield return p("states", Path.Combine(u, "states")); break;
        case "xenia": yield return new Place { Name = "content", Dir = Path.Combine(u, "content"), Only = f => Regex.IsMatch(f.Substring(u.Length), @"\\(00000001|00010000)\\") }; break; // saves and profiles, not downloads
        case "vita3k": yield return p("savedata", Path.Combine(Folders.Vita(i), @"ux0\user\00\savedata")); yield return p("trophy", Path.Combine(Folders.Vita(i), @"ux0\user\00\trophy")); break;
        case "shadps4": yield return new Place { Name = "user", Dir = u, Only = f => f.Substring(u.Length).IndexOf(@"\savedata\", StringComparison.OrdinalIgnoreCase) >= 0 }; break;
        case "mgba": case "melonds": {
          int n = 0; var mine = games.Where(g => g.Console != null && g.Console.Engines.Any(e => Emulators.EngineEmulator(e) == i.id)).GroupBy(g => Path.GetDirectoryName(g.path), StringComparer.OrdinalIgnoreCase);
          foreach (var d in mine.OrderBy(d => d.Key, StringComparer.OrdinalIgnoreCase)) { var names = new HashSet<string>(d.Select(g => Path.GetFileNameWithoutExtension(g.path)), StringComparer.OrdinalIgnoreCase); yield return new Place { Name = "games" + ++n, Dir = d.Key, Deep = false, Only = f => Beside.IsMatch(Path.GetExtension(f)) && names.Contains(Path.GetFileNameWithoutExtension(f)) }; }
          break;
        }
      }
    }
    static List<string> Files(Place p) {
      try { return !Directory.Exists(p.Dir) ? new List<string>() : Directory.GetFiles(p.Dir, "*", p.Deep ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).Where(f => p.Only(f)).ToList(); }
      catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new Problem("Pulsar couldn't read all the saves in " + p.Dir + ": " + e.Message, e); } // half a backup would look like a whole one
    }
    /// <summary>How many save files there are and when the last one changed.</summary>
    public static (int Count, long Size, DateTime Newest) Look(Installed i, IEnumerable<Game> games) {
      int n = 0; long size = 0; var last = DateTime.MinValue; foreach (var p in Places(i, games.ToList())) foreach (var f in Files(p)) { var x = new FileInfo(f); if (!x.Exists) continue; n++; size += x.Length; if (x.LastWriteTimeUtc > last) last = x.LastWriteTimeUtc; }
      return (n, size, last);
    }

    public class Backup { public string File, Emulator; public DateTime Made; public long Size; public bool Auto; }
    static readonly Regex Name = new Regex(@"\A([a-z0-9]+)-(\d{8}-\d{6}-\d{3})(-auto)?\.zip\z"); const string Stamp = "yyyyMMdd-HHmmss-fff";
    public static List<Backup> List(string dir) {
      FileInfo[] all; try { if (!Directory.Exists(dir)) return new List<Backup>(); all = new DirectoryInfo(dir).GetFiles("*.zip"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return new List<Backup>(); }
      return all.Select(f => { var m = Name.Match(f.Name); return m.Success && DateTime.TryParseExact(m.Groups[2].Value, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? new Backup { File = f.FullName, Emulator = m.Groups[1].Value, Made = t, Size = f.Length, Auto = m.Groups[3].Success } : null; }).Where(b => b != null).OrderByDescending(b => b.Made).ToList();
    }

    /// <summary>Makes a backup. Gives back null when there's nothing to save. Automatic ones are skipped when nothing changed, and only the newest few are kept.</summary>
    public static Backup Make(Installed i, IEnumerable<Game> games, string dir, bool auto = false, int keep = 10) {
      var all = games.ToList(); var look = Look(i, all); if (look.Count == 0) return null; var before = List(dir).Where(b => b.Emulator == i.id).ToList();
      if (auto && before.Count > 0 && before[0].Made.AddMilliseconds(1) > look.Newest) return null; if (auto && look.Size > 4L << 30) return null; // a whole Xbox disk after every game would fill the PC
      try { Directory.CreateDirectory(dir); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new Problem("The save backup didn't work: " + e.Message, e); } string file; var now = DateTime.UtcNow; while (File.Exists(file = Path.Combine(dir, i.id + "-" + now.ToString(Stamp, CultureInfo.InvariantCulture) + (auto ? "-auto" : "") + ".zip"))) now = now.AddMilliseconds(1); string part = file + ".part"; var index = new List<Dictionary<string, string>>();
      try {
        using (var z = new ZipArchive(new FileStream(part, FileMode.Create), ZipArchiveMode.Create)) {
          foreach (var p in Places(i, all)) {
            var files = Files(p); if (files.Count == 0) continue; string root = p.Dir.TrimEnd('\\'); index.Add(new Dictionary<string, string> { { "name", p.Name }, { "folder", root } });
            foreach (var f in files) { var e = z.CreateEntry(p.Name + "/" + f.Substring(root.Length + 1).Replace('\\', '/'), CompressionLevel.Fastest); e.LastWriteTime = File.GetLastWriteTime(f) < new DateTime(1980, 1, 2) ? new DateTime(1980, 1, 2) : File.GetLastWriteTime(f); using (var a = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var b = e.Open()) a.CopyTo(b); }
          }
          using (var w = new StreamWriter(z.CreateEntry("pulsar.json").Open(), new UTF8Encoding(false))) w.Write(Store.Json.Serialize(index));
        }
        File.Move(part, file);
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new Problem("The save backup didn't work: " + e.Message, e); } finally { Drop(part); }
      foreach (var b in before.Where(b => b.Auto).Skip(Math.Max(1, keep) - 1)) if (auto) try { File.Delete(b.File); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
      return List(dir).First(b => Path.GetFileName(b.File) == Path.GetFileName(file));
    }

    static void Drop(string f) { try { if (File.Exists(f)) File.Delete(f); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }

    /// <summary>Puts the files of a backup back. What's there now is backed up first. Newer files that aren't in the backup stay.</summary>
    public static int Restore(Backup b, Installed i, IEnumerable<Game> games, string dir) {
      if (Launcher.Running(i)) throw new Problem("Close " + Emulators.Get(i.id).Name + " first, then try again."); var all = games.ToList(); var places = Places(i, all).ToList(); var safe = Make(i, all, dir);
      try {
        using (var z = ZipFile.OpenRead(b.File)) {
          var was = new Dictionary<string, string>(); var e0 = z.GetEntry("pulsar.json"); if (e0 != null) using (var r = new StreamReader(e0.Open())) foreach (var x in Store.Json.Deserialize<List<Dictionary<string, string>>>(r.ReadToEnd()) ?? new List<Dictionary<string, string>>()) if (x.ContainsKey("name") && x.ContainsKey("folder")) was[x["name"]] = x["folder"];
          var plan = new List<KeyValuePair<ZipArchiveEntry, string>>();
          foreach (var e in z.Entries.Where(e => e.FullName != "pulsar.json" && !e.FullName.EndsWith("/"))) {
            int cut = e.FullName.IndexOf('/'); if (cut < 1) continue; string name = e.FullName.Substring(0, cut); was.TryGetValue(name, out var folder);
            // Only ever into a folder this emulator really saves in. The zip itself doesn't get to choose one.
            var p = name.StartsWith("games") ? places.FirstOrDefault(x => folder != null && string.Equals(x.Dir.TrimEnd('\\'), folder, StringComparison.OrdinalIgnoreCase)) : places.FirstOrDefault(x => x.Name == name); if (p == null) continue;
            string f = Path.GetFullPath(Path.Combine(p.Dir, e.FullName.Substring(cut + 1))); if (!f.StartsWith(Path.GetFullPath(p.Dir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) || !p.Only(f)) throw new Problem("This backup has been changed and isn't safe to use."); plan.Add(new KeyValuePair<ZipArchiveEntry, string>(e, f));
          }
          if (plan.Count == 0) throw new Problem("Nothing in this backup fits the folders you have now.");
          if (safe == null && plan.Any(x => File.Exists(x.Value))) throw new Problem("What's there now couldn't be backed up first, so nothing was changed.");
          foreach (var x in plan) { Directory.CreateDirectory(Path.GetDirectoryName(x.Value)); var part = x.Value + ".pulsar"; try { x.Key.ExtractToFile(part, true); if (File.Exists(x.Value)) File.Replace(part, x.Value, null); else File.Move(part, x.Value); } finally { Drop(part); } }
          return plan.Count;
        }
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is ArgumentException || e is NotSupportedException) { throw new Problem("Couldn't bring the saves back: " + e.Message, e); }
    }
  }
}
