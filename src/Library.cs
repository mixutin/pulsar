using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Pulsar {
  public class Game {
    public string id { get; set; } public string path { get; set; } public string system { get; set; }
    /// <summary>The short title on screen, and the full name from the public list ("Name (USA)"), when the file was recognised.</summary>
    public string title { get; set; } public string full { get; set; }
    public string serial { get; set; } public string crc { get; set; } public long size { get; set; } public long changed { get; set; }
    public bool favourite { get; set; } public bool hidden { get; set; } public bool missing { get; set; } public bool ownTitle { get; set; } public bool ownSystem { get; set; }
    /// <summary>The emulator chosen for this game only, like "retroarch:bsnes". Empty follows the console.</summary>
    public string engine { get; set; }
    /// <summary>The file is encrypted, so it can't be played as it is.</summary>
    public bool locked { get; set; }
    /// <summary>The user chose to start it without the console's own files, so it isn't asked every time.</summary>
    public bool anyway { get; set; }
    /// <summary>Which round of file detection looked at it. After the app learns new consoles, unclear files get another look.</summary>
    public int round { get; set; }
    public string cover { get; set; } public bool noCover { get; set; }
    public long seconds { get; set; } public int plays { get; set; } public string last { get; set; } public string added { get; set; }
    /// <summary>All discs of a game that has more than one, in order. The first is also in path.</summary>
    public List<string> discs { get; set; } public int disc { get; set; }
    [ScriptIgnore] public DateTime LastPlayed => Date(last);
    [ScriptIgnore] public DateTime AddedAt => Date(added);
    [ScriptIgnore] public GameSystem Console => Systems.Get(system);
    [ScriptIgnore] public string Playing => discs != null && disc > 0 && disc < discs.Count ? discs[disc] : path;
    /// <summary>Takes over everything from a newer copy, so whoever holds this game keeps the right one.</summary>
    public void Become(Game g) { foreach (var p in typeof(Game).GetProperties()) if (p.CanWrite) p.SetValue(this, p.GetValue(g)); }
    public Game Copy() { var g = (Game)MemberwiseClone(); g.discs = discs?.ToList(); return g; }
    static DateTime Date(string s) => DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.MinValue;
  }

  public class Installed {
    public string id { get; set; } public string exe { get; set; } public string version { get; set; }
    /// <summary>True when the app put it there itself. Only those are updated and removed.</summary>
    public bool managed { get; set; }
    [ScriptIgnore] public string Dir => Path.GetDirectoryName(exe);
    [ScriptIgnore] public bool There => exe != null && File.Exists(exe);
  }

  public class Options {
    public bool fullscreen { get; set; } = true; public bool titles { get; set; } = true; public bool wiki { get; set; } = true; public bool backups { get; set; } = true; public int keep { get; set; } = 10;
    public bool? motion { get; set; } public bool sky { get; set; } = true; public bool padQuit { get; set; } public string sort { get; set; } = "title";
    public string igdbId { get; set; } public string igdbSecret { get; set; } /* locked to this Windows account */ public string emulatorDir { get; set; } public string backupDir { get; set; } public string tab { get; set; }
    /// <summary>Agreed to the no-piracy text. People who had Pulsar before it was there see it once too.</summary>
    public bool agreed { get; set; }
  }

  public class State {
    public int format { get; set; } = 1; public List<string> folders { get; set; } = new List<string>(); public List<Game> games { get; set; } = new List<Game>();
    public List<Installed> emulators { get; set; } = new List<Installed>(); public Dictionary<string, string> engines { get; set; } = new Dictionary<string, string>(); public Options options { get; set; } = new Options();
  }

  public static class Store {
    static readonly object gate = new object();
    public static JavaScriptSerializer Json => new JavaScriptSerializer { MaxJsonLength = 256 << 20 };
    public static State Load(string file) {
      foreach (var f in new[] { file, file + ".bak" }) {
        if (!File.Exists(f)) continue; string text = Read(f);
        try { var s = Json.Deserialize<State>(text); if (s != null) return Tidy(s); }
        catch (Exception) { try { File.Copy(f, f + ".broken", true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } } // the serializer throws all kinds of things for damaged text
      }
      return new State();
    }
    /// <summary>A backup or sync program can hold the file for a moment. Starting empty then would throw the library away.</summary>
    static string Read(string f) { for (int i = 0; ; i++) try { return File.ReadAllText(f); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { if (i >= 20) throw new Problem("Another program is holding your library file, or Windows doesn't let Pulsar read it:\n" + f, e); Thread.Sleep(100); } }
    static State Tidy(State s) {
      s.folders = s.folders ?? new List<string>(); s.games = (s.games ?? new List<Game>()).Where(g => g?.path != null).ToList(); s.emulators = (s.emulators ?? new List<Installed>()).Where(e => e?.exe != null && Emulators.Get(e.id) != null).ToList();
      s.engines = s.engines ?? new Dictionary<string, string>(); s.options = s.options ?? new Options(); foreach (var g in s.games) g.id = g.id ?? Guid.NewGuid().ToString("N"); return s;
    }
    /// <summary>The details of the games. They can be looked up again, so a damaged file isn't the end, but what the user wrote is in there too: the copy from before is tried next.</summary>
    public static Dictionary<string, About> ReadNotes(string file) {
      foreach (var f in new[] { file, file + ".bak" }) if (File.Exists(f)) { string text = Read(f); try { var d = Json.Deserialize<Dictionary<string, About>>(text); if (d != null) return d.Where(x => x.Value != null).ToDictionary(x => x.Key, x => x.Value); } catch (Exception) { try { File.Copy(f, f + ".broken", true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } } }
      return new Dictionary<string, About>();
    }
    /// <summary>Writes beside the old file first, so a crash or a full disk never leaves half a library.</summary>
    public static void Save(string file, State s) => Write(file, s);
    public static void Write(string file, object what) {
      lock (gate) { string text = Json.Serialize(what), next = file + ".new"; Directory.CreateDirectory(Path.GetDirectoryName(file)); using (var f = new FileStream(next, FileMode.Create)) { var b = Encoding.UTF8.GetBytes(text); f.Write(b, 0, b.Length); f.Flush(true); } if (File.Exists(file)) File.Replace(next, file, file + ".bak"); else File.Move(next, file); }
    }
  }

  /// <summary>Names from the public lists of libretro-database (CC BY-SA 4.0). Whole lists are fetched, so nobody learns which games are here.</summary>
  public class Titles {
    readonly Dictionary<string, string> byCrc = new Dictionary<string, string>(), bySerial = new Dictionary<string, string>();
    public int Count => byCrc.Count + bySerial.Count;
    static readonly Regex Field = new Regex(@"\b(name|serial|crc)\s+(?:""([^""]*)""|(\S+))");
    public static Titles Parse(TextReader r) {
      var t = new Titles(); string line, name = null; bool head = true;
      while ((line = r.ReadLine()) != null) {
        line = line.Trim(); if (line.StartsWith("game (")) { head = false; name = null; continue; } if (head) continue;
        if (line.StartsWith("name ")) { var m = Field.Match(line); name = m.Groups[2].Value; }
        else if (line.StartsWith("rom (") && name != null) {
          foreach (Match m in Field.Matches(line)) { string v = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value; if (m.Groups[1].Value == "crc") Put(t.byCrc, v.ToUpperInvariant().PadLeft(8, '0'), name); else if (m.Groups[1].Value == "serial") foreach (var s in Serials(v)) if (!t.bySerial.TryGetValue(s, out var had)) t.bySerial[s] = name; else if (had != null && had != name && Names.Key(Names.WithoutDisc(had)) != Names.Key(Names.WithoutDisc(name))) t.bySerial[s] = null; /* different games share it, so it proves nothing */ }
        }
      }
      return t;
    }
    static void Put(Dictionary<string, string> d, string k, string v) { if (!d.ContainsKey(k)) d[k] = v; }
    static string Norm(string s) => Regex.Replace(s.ToUpperInvariant(), "[^A-Z0-9]", "");
    /// <summary>Discs of Nintendo carry only the middle of the printed number: GALE01 on the disc is DL-DOL-GALE-USA on the box.</summary>
    static IEnumerable<string> Serials(string s) { yield return Norm(s); var m = Regex.Match(s, @"\A(?:DL-DOL|DOL|RVL|NTR|TWL|NUS)-([A-Z0-9]{4})(?:-|\z)"); if (m.Success) yield return "*" + m.Groups[1].Value; }
    public string Find(string crc, string serial) {
      if (crc != null && byCrc.TryGetValue(crc, out var n)) return n; if (string.IsNullOrEmpty(serial)) return null; string s = Norm(serial);
      return bySerial.TryGetValue(s, out n) || s.Length >= 4 && bySerial.TryGetValue("*" + s.Substring(0, 4), out n) ? n : null;
    }
  }

  public static class Names {
    static readonly Regex Tags = new Regex(@"\s*[\(\[][^\)\]]*[\)\]]"), DiscTag = new Regex(@"\s*[\(\[]?\b(?:Disc|Disk|CD)\s*(\d+|[A-D])\b(?:\s*of\s*\d+)?[\)\]]?", RegexOptions.IgnoreCase), Article = new Regex(@"\A(.+?), (The|A|An|Le|La|Les|Der|Die|Das|El|Los|Il)\b(.*)\z");
    public static string Pretty(string name) {
      name = Short(name);      string s = Tags.Replace(name.Contains(" ") ? name : name.Replace('_', ' '), "").Trim(); var m = Article.Match(s); if (m.Success) s = m.Groups[2].Value + " " + m.Groups[1].Value + m.Groups[3].Value;
      s = Regex.Replace(s, @"\s+", " ").Trim(); return s == "" ? name : s;
    }
    /// <summary>No game has a name this long. Damaged files do.</summary>
    public static string Short(string name) => name != null && name.Length > 250 ? name.Substring(0, 250) : name;
    /// <summary>The number of a disc in a name, or 0.</summary>
    public static int Disc(string name) { var m = Regex.Match(name, @"[\(\[ _-](?:Disc|Disk|CD)[ _]?(\d{1,2}|[A-D])(?=[\)\] _-]|\s+of\s|\z)", RegexOptions.IgnoreCase); if (!m.Success) return 0; string v = m.Groups[1].Value.ToUpperInvariant(); return char.IsDigit(v[0]) ? int.Parse(v) : v[0] - 'A' + 1; }
    public static string WithoutDisc(string name) => DiscTag.Replace(name, "").Trim();
    /// <summary>For comparing titles from different places.</summary>
    public static string Key(string title) {
      string s = Pretty(title).Normalize(NormalizationForm.FormD).ToLowerInvariant().Replace("&", " and "); s = new string(s.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
      return string.Join(" ", s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "the" && w != "a" && w != "an").Select(w => Roman.TryGetValue(w, out var n) ? n : w));
    }
    static readonly Dictionary<string, string> Roman = new Dictionary<string, string> { { "ii", "2" }, { "iii", "3" }, { "iv", "4" }, { "v", "5" }, { "vi", "6" }, { "vii", "7" }, { "viii", "8" }, { "ix", "9" } };
    /// <summary>For sorting: "The Legend" goes under L.</summary>
    public static string Sort(string title) => Regex.Replace(title, @"\A(The|A|An) ", "", RegexOptions.IgnoreCase);
  }

  public class ScanResult { public int Added, Updated, Missing, Unsure; public List<string> Unreadable = new List<string>(); }

  /// <summary>Goes through the user's folders. It only reads.</summary>
  public class Scanner {
    readonly Func<GameSystem, Titles> titles; readonly HashSet<string> avoid;
    /// <summary>avoid: emulator folders, whose own files are not games.</summary>
    public Scanner(Func<GameSystem, Titles> titles = null, IEnumerable<string> avoid = null) { this.titles = titles ?? (s => null); this.avoid = new HashSet<string>((avoid ?? new string[0]).Select(Clean), StringComparer.OrdinalIgnoreCase); }
    /// <summary>Without the last backslash, except for a whole drive: "E:" means something else than "E:\\".</summary>
    static string Clean(string p) { p = Path.GetFullPath(p); return p.Length <= Path.GetPathRoot(p).Length ? p : p.TrimEnd('\\'); }

    /// <summary>Works on copies and gives back the new list; the caller swaps it in.</summary>
    public List<Game> Run(IList<string> folders, IList<Game> known, ScanResult result, Action<string, int> progress = null, CancellationToken stop = default, IList<string> installed = null) {
      known = known.Select(g => g.Copy()).ToList(); var old = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase); foreach (var g in known) old[g.path] = g; var all = new List<Game>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var a in avoid.ToList()) if (folders.Select(Clean).Any(r => string.Equals(r, a, StringComparison.OrdinalIgnoreCase) || Under(r, a))) avoid.Remove(a); // a folder the user picked always counts
      var inside = (installed ?? new string[0]).Select(Clean).Where(Directory.Exists).ToList(); // games installed into an emulator, such as PlayStation 3 downloads
      foreach (var root in folders.Select(Clean).Concat(inside).Distinct(StringComparer.OrdinalIgnoreCase)) {
        if (!Directory.Exists(root)) { result.Unreadable.Add(root); continue; }
        foreach (var dir in Dirs(root, result, stop)) {
          stop.ThrowIfCancellationRequested(); progress?.Invoke(dir, all.Count); var whole = one = Whole.Look(dir); if (whole?.File != null && Detect.Ext(whole.File) == "xex" && (dir == root || Collection(dir))) one = null; /* somebody's whole collection can have a stray default.xex at the top */ if (whole != null) { if (!whole.Skip && seen.Add(whole.File) && Take(whole.File, root, old, whole) is Game w) all.Add(w); if (one != null) continue; }
          string[] files; try { files = Directory.GetFiles(dir); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { result.Unreadable.Add(dir); continue; }
          var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
          foreach (var f in files.Where(f => { var x = Detect.Ext(f); return x == "m3u" || x == "cue" || x == "gdi" || x == "ccd"; }).OrderBy(f => Detect.Ext(f) == "m3u" ? 0 : 1)) foreach (var p in Detect.Parts(f)) used.Add(p);
          foreach (var f in files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) {
            if (used.Contains(f) || seen.Contains(f) || f.EndsWith(".rpx", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.ChangeExtension(f, "wuhb"))) continue; stop.ThrowIfCancellationRequested(); string ext = Detect.Ext(f); if (Systems.ByType(ext) == null && !Systems.SharedTypes.Contains(ext) && ext != "" && ext != "zip" && ext != "7z") continue;
            var g = Take(f, root, old, null); if (g == null) continue; seen.Add(f); all.Add(g); if (g.system == null) result.Unsure++;
          }
        }
      }
      all = Discs(all);
      // The copy an emulator made for itself isn't another game when the file it came from is here too.
      if (inside.Count > 0) { var have = new HashSet<string>(all.Where(g => g.serial != null && !inside.Any(i => Under(g.path, i))).Select(g => g.system + g.serial)); all.RemoveAll(g => g.serial != null && inside.Any(i => Under(g.path, i)) && have.Contains(g.system + g.serial)); }
      // What's gone keeps its play time. A file that was moved is the same game again.
      var now = new HashSet<string>(all.SelectMany(g => g.discs ?? new List<string> { g.path }), StringComparer.OrdinalIgnoreCase); var fresh = all.Where(g => !old.ContainsKey(g.path)).ToList();
      // Disc 2 was here by itself, and now it's part of a whole game.
      var heads = new HashSet<string>(all.Select(g => g.path), StringComparer.OrdinalIgnoreCase); foreach (var g in known.Where(g => now.Contains(g.path) && !heads.Contains(g.path))) { var whole = all.First(x => x.discs != null && x.discs.Contains(g.path, StringComparer.OrdinalIgnoreCase)); if (fresh.Remove(whole)) { bool own = g.ownTitle; g.ownTitle = false; Keep(g, whole); whole.disc = 0; if (own) { whole.title = Names.WithoutDisc(g.title); whole.ownTitle = true; } } else Add(g, whole); }
      foreach (var g in known.Where(g => !now.Contains(g.path))) {
        bool same(Game n) => n.size == g.size && n.system == g.system; bool called(Game n) => Label(n.path).Equals(Label(g.path), StringComparison.OrdinalIgnoreCase);
        var moved = fresh.FirstOrDefault(n => same(n) && (n.crc != null || g.crc != null ? n.crc == g.crc : n.serial == g.serial && called(n))) ?? (g.crc == null && g.serial != null ? fresh.FirstOrDefault(n => same(n) && n.crc == null && n.serial == g.serial) : null); // the last one was renamed
        if (moved != null) { fresh.Remove(moved); Keep(g, moved); continue; }
        // The same game, once inside an emulator and once in the user's folder. Whichever stays keeps the hours.
        var twin = g.serial == null ? null : all.FirstOrDefault(n => n.system == g.system && n.serial == g.serial && inside.Any(i => Under(n.path, i)) != inside.Any(i => Under(g.path, i)));
        if (twin != null) { if (fresh.Remove(twin)) Keep(g, twin); else Add(g, twin); continue; }
        if (g.plays == 0 && !g.favourite && File.Exists(g.path) && Belongs(g.path)) continue; // an older Pulsar took part of a game for a game
        if (!folders.Concat(inside).Any(r => Under(g.path, r))) { if (g.plays == 0 && !g.favourite) continue; } // its folder was taken out of the list
        g.missing = true; result.Missing++; all.Add(g);
      }
      result.Added = fresh.Count; return all;
    }
    static void Add(Game from, Game to) { to.seconds += from.seconds; to.plays += from.plays; to.favourite |= from.favourite; if (string.CompareOrdinal(from.last, to.last) > 0) to.last = from.last; }
    static bool Collection(string dir) { try { return Directory.GetDirectories(dir).Any(d => File.Exists(Path.Combine(d, "default.xex"))); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; } }
    static bool Belongs(string file) { var d = Path.GetDirectoryName(file); for (int k = 0; k < 3 && d != null; k++, d = Path.GetDirectoryName(d)) if (Whole.Look(d)?.Skip == true) return true; return false; }
    static readonly HashSet<string> plain = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "eboot.bin", "default.xex", "main.dol", "boot.dol", "title.tmd" }, parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "USRDIR", "PS3_GAME", "sys", "code", "DATA" };
    /// <summary>What a file is called, for people. Files that are called the same in every game go by their folder, and a folder that only says "Disc 2" by the one around it too.</summary>
    public static string Label(string file) { Around(file, out var n); return n; }
    /// <summary>The same, and gives back the folder it's in.</summary>
    static string Around(string file, out string name) {
      string d = Path.GetDirectoryName(file); bool by = plain.Contains(Path.GetFileName(file)); if (!by && !(Path.GetFileName(d) == "code" && Detect.Ext(file) == "rpx")) { name = Detect.Ext(file) == "" ? Path.GetFileName(file) : Path.GetFileNameWithoutExtension(file); return d; }
      while (d != null && parts.Contains(Path.GetFileName(d)) && Path.GetDirectoryName(d) != null) d = Path.GetDirectoryName(d); name = Path.GetFileName(d); string up = Path.GetDirectoryName(d); if (up != null && Path.GetFileName(up) != "" && Names.Disc(" " + name) > 0 && Names.WithoutDisc(name) == "") { name = Path.GetFileName(up) + " (Disc " + Names.Disc(" " + name) + ")"; up = Path.GetDirectoryName(up); } return up ?? d;
    }
    public static bool Under(string file, string dir) => file.StartsWith(Clean(dir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    /// <summary>What belongs to the user and not to the file. Also used to bring over what changed while a scan ran.</summary>
    public static void Keep(Game from, Game to) { to.id = from.id; to.favourite = from.favourite; to.hidden = from.hidden; to.engine = from.engine; to.cover = from.cover; to.noCover = from.noCover; to.seconds = from.seconds; to.plays = from.plays; to.last = from.last; to.added = from.added; to.disc = from.disc; to.anyway = from.anyway; if (from.ownTitle) { to.title = from.title; to.ownTitle = true; } if (from.ownSystem) { to.system = from.system; to.ownSystem = true; } }

    /// <summary>Set while a folder is looked at: one that is a game by itself has no more games inside.</summary>
    Whole one;
    static readonly HashSet<string> Tools = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", ".svn", ".hg", ".stversions", ".stfolder", ".sync", ".Trashes", ".Spotlight-V100" };
    IEnumerable<string> Dirs(string root, ScanResult result, CancellationToken stop) {
      var todo = new Stack<string>(); todo.Push(root);
      while (todo.Count > 0) {
        stop.ThrowIfCancellationRequested(); var d = todo.Pop(); if (avoid.Contains(Clean(d))) continue; yield return d; if (one != null) continue; string[] sub;
        try { sub = Directory.GetDirectories(d); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { result.Unreadable.Add(d); continue; }
        foreach (var s in sub.OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase)) { if (Tools.Contains(Path.GetFileName(s))) continue; try { var a = File.GetAttributes(s); if ((a & (FileAttributes.ReparsePoint | FileAttributes.System)) == 0) todo.Push(s); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }
      }
    }
    /// <summary>Goes up when Detect learns to tell something apart that it got wrong before.</summary>
    const int Round = 2;
    Game Take(string file, string root, Dictionary<string, Game> old, Whole whole) {
      FileInfo i; long size, changed; try { i = new FileInfo(file); size = i.Length; changed = i.LastWriteTimeUtc.Ticks; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
      old.TryGetValue(file, out var g); bool same = g != null && g.size == size && g.changed == changed && g.system != null && (g.round == Round || g.system != "xbox" && g.system != "ps3"); if (g == null) g = new Game { id = Guid.NewGuid().ToString("N"), path = file, added = DateTime.UtcNow.ToString("o") };
      g.missing = false; g.discs = null; string bare = Label(file);
      if (!same) {
        var f = whole?.Found ?? Detect.Look(file); if (f.Extra) return null;
        string ext = Detect.Ext(file), sys = f.System ?? Guess(file, ext, root); if (sys == null && !Asks(ext, size)) return null;
        if (!g.ownSystem) g.system = sys; g.size = size; g.changed = changed; g.round = Round; g.locked = f.Locked; g.serial = f.Serial ?? (f.System == "vita" || f.System == "ps4" || f.System == "ps3" ? f.Id : null); g.full = null; var s = Systems.Get(g.system);
        uint? crc = f.Crc ?? (s != null && !s.Disc && ext != "zip" && ext != "7z" && size <= 1L << 30 ? Detect.Crc.Of(file, g.system) : null); g.crc = crc == null ? null : crc.Value.ToString("X8");
        if (!g.ownTitle) g.title = Names.Short(f.Title) ?? Names.Pretty(f.Inner != null && f.System != null ? Path.GetFileNameWithoutExtension(f.Inner) : bare);
      }
      if (g.full == null && g.Console != null) { var n = titles(g.Console)?.Find(g.crc, Catalog.Changed(g) ? null : g.serial); if (n != null) { int d = Names.Disc(bare); g.full = d > 1 && Names.Disc(n) == 1 ? Names.WithoutDisc(n) + " (Disc " + d + ")" : n; if (!g.ownTitle) g.title = Names.Pretty(n); } }
      return g;
    }
    static string Guess(string file, string ext, string root) {
      var own = Systems.ByType(ext); if (own != null) return own.Id; if (ext == "dol" && File.Exists(Path.Combine(Path.GetDirectoryName(file), "meta.xml"))) return "wii"; /* homebrew */ var dir = Systems.ByFolder(file, root); if (dir == null) return null;
      return dir.Shared.Contains(ext) || ext == "zip" && !dir.Disc || ext == "7z" && !dir.Disc ? dir.Id : null;
    }
    /// <summary>Unknown disc images are listed for the user to pick a console. Loose .bin, .zip and the like are too often something else.</summary>
    static bool Asks(string ext, long size) => (ext == "chd" || ext == "iso" || ext == "cue" || ext == "rvz") && (ext == "cue" || size > 1 << 20);

    /// <summary>Puts "(Disc 1)", "(Disc 2)" and so on together as one game.</summary>
    static List<Game> Discs(List<Game> all) {
      // Downloaded Xbox 360 games have a file for each disc, with names that say nothing. Two copies of the same disc stay apart.
      var packs = new HashSet<Game>(all.Where(g => g.system == "xbox360" && g.serial != null && Detect.Ext(g.path) == "").GroupBy(g => g.serial).Where(x => x.Count() > 1 && x.Select(g => Newer.DiscOf(g.path)).Distinct().Count() == x.Count()).SelectMany(x => x));
      var r = new List<Game>(); foreach (var set in all.GroupBy(g => { if (packs.Contains(g)) return g.system + "|" + g.serial; string at = Around(g.path, out string n); return g.Console != null && g.Console.Disc && Names.Disc(n) > 0 && Detect.Ext(g.path) != "m3u" ? g.system + "|" + at + "|" + Names.WithoutDisc(n) : g.path; }, StringComparer.OrdinalIgnoreCase)) {
        var l = set.OrderBy(g => packs.Contains(g) ? Newer.DiscOf(g.path) : Names.Disc(Label(g.path))).ToList(); if (l.Count > 1) { l[0].discs = l.Select(g => g.path).ToList(); if (l[0].disc >= l.Count) l[0].disc = 0; if (!l[0].ownTitle) l[0].title = Names.WithoutDisc(l[0].title); } r.Add(l[0]);
      }
      return r;
    }
  }
}
