using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Pulsar {
  /// <summary>What's known about one game. Every source has its own layer, so a new lookup can never touch what the user wrote. Never changed in place: a changed copy takes its spot.</summary>
  public class About {
    public static readonly string[] Fields = { "description", "released", "developer", "publisher", "genre", "players", "region", "languages" };
    /// <summary>Written by the user, from the public list, from Wikipedia or IGDB, and from inside the game file. The first one that has something is shown.</summary>
    public Dictionary<string, string> own { get; set; } public Dictionary<string, string> list { get; set; } public Dictionary<string, string> web { get; set; } public Dictionary<string, string> file { get; set; }
    /// <summary>How the list knew the game: "sum" (checksum), "number", "title" (a guess) or "user".</summary>
    public string how { get; set; }
    /// <summary>The same for the web layer: "title" is a guess, "known" had a name that was certain, "user" was picked by hand.</summary>
    public string webHow { get; set; }
    /// <summary>The name in the list, and the page on the web.</summary>
    public string entry { get; set; } public string site { get; set; } public string link { get; set; } public string page { get; set; }
    /// <summary>The user said that none of the matches is right.</summary>
    public bool none { get; set; }
    /// <summary>What the last match was made from. When it changes, the game is looked up again.</summary>
    public string stamp { get; set; } public string asked { get; set; } public string path { get; set; } public List<string> pictures { get; set; }
    public string Get(string f) => In(own, f) ?? In(list, f) ?? In(web, f) ?? In(file, f);
    /// <summary>Who gave this field: "own", "list", "web", "file" or null.</summary>
    public string From(string f) => In(own, f) != null ? "own" : In(list, f) != null ? "list" : In(web, f) != null ? "web" : In(file, f) != null ? "file" : null;
    static string In(Dictionary<string, string> d, string f) => d != null && d.TryGetValue(f, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;
    [System.Web.Script.Serialization.ScriptIgnore] public bool Unsure => how == "title" && Used("list") || webHow == "title" && Used("web"); bool Used(string layer) => Fields.Any(f => From(f) == layer);
    [System.Web.Script.Serialization.ScriptIgnore] public bool Touched => own != null && own.Count > 0 || how == "user" || webHow == "user" || none;
    /// <summary>The start of a long text, up to a whole word where the language has spaces.</summary>
    public static string Cut(string d, int at = 380) { if (d.Length <= at) return d; int n = d.LastIndexOf(' ', at); if (n < at / 2) { n = at; if (char.IsLowSurrogate(d[n])) n--; } return d.Substring(0, n).TrimEnd(',', '.', ' ') + "…"; }
    public About Copy() { var a = (About)MemberwiseClone(); a.own = own == null ? null : new Dictionary<string, string>(own); return a; }
    public About With(string field, string value) { var a = Copy(); a.own = a.own ?? new Dictionary<string, string>(); if (string.IsNullOrWhiteSpace(value)) a.own.Remove(field); else a.own[field] = value.Trim(); return a; }

    // ---- values that can be compared ----
    [System.Web.Script.Serialization.ScriptIgnore] public int Year { get { var m = Regex.Match(Get("released") ?? "", @"\b(19[5-9]\d|20\d\d)\b"); return m.Success ? int.Parse(m.Value) : 0; } }
    [System.Web.Script.Serialization.ScriptIgnore] public int Players { get { var m = Regex.Matches(Get("players") ?? "", @"\d{1,3}"); return m.Count == 0 ? 0 : m.Cast<Match>().Max(x => int.Parse(x.Value)); } }
    [System.Web.Script.Serialization.ScriptIgnore] public string[] Genres => Split(Get("genre")).Select(Genre).Distinct().ToArray(); [System.Web.Script.Serialization.ScriptIgnore] public string[] Regions => Split(Get("region"));
    static string[] Split(string s) => (s ?? "").Split(new[] { " / ", ", ", ";" }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "" && x != "N/A").Distinct().ToArray();
    static readonly Dictionary<string, string> same = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Role-playing (RPG)", "Role-playing" }, { "Role-playing video game", "Role-playing" }, { "Action role-playing game", "Action role-playing" }, { "Platform", "Platformer" }, { "Platform game", "Platformer" }, { "Shoot'em Up", "Shoot 'em up" }, { "Beat'em Up", "Beat 'em up" }, { "Lightgun Shooter", "Light gun" }, { "Gun", "Light gun" }, { "Sing", "Music" } };
    /// <summary>One spelling for each genre, whichever source it came from.</summary>
    public static string Genre(string g) { g = Regex.Replace(g.Trim(), @"\s+(video )?game\z", "", RegexOptions.IgnoreCase); if (same.TryGetValue(g, out var s)) return s; return g == "" ? g : char.ToUpperInvariant(g[0]) + g.Substring(1); }
    /// <summary>"2001-11-13" as people write it.</summary>
    public static string Date(string d) { foreach (var f in new[] { new[] { "yyyy-MM-dd", "d MMMM yyyy" }, new[] { "yyyy-MM", "MMMM yyyy" } }) if (DateTime.TryParseExact(d, f[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return t.ToString(f[1], CultureInfo.InvariantCulture); return d; }
    public static string PlayersText(string p) => p == null ? null : p == "1" ? "1 player" : Regex.IsMatch(p, @"\A\d+\z") ? "Up to " + p + " players" : p;
  }

  /// <summary>One console's list from libretro-database (CC BY-SA 4.0), in RetroArch's own file format. Whole lists are fetched, so nobody learns which games are here.</summary>
  public class Catalog {
    public class Entry { public string Name, Description, Genre, Developer, Publisher, Region, Languages, Serial, Crc; public int Year, Month, Users; public int Filled => (Description != null ? 2 : 0) + (Genre != null ? 2 : 0) + (Developer != null ? 1 : 0) + (Publisher != null ? 1 : 0) + (Year > 0 ? 2 : 0) + (Users > 0 ? 1 : 0); }
    public readonly List<Entry> Entries = new List<Entry>(); readonly Dictionary<string, List<Entry>> crc = new Dictionary<string, List<Entry>>(), serial = new Dictionary<string, List<Entry>>(), title = new Dictionary<string, List<Entry>>(), name = new Dictionary<string, List<Entry>>();

    /// <summary>Throws InvalidDataException when it isn't such a file, or a damaged one.</summary>
    public static Catalog Read(byte[] b) {
      if (b.Length < 17 || Encoding.ASCII.GetString(b, 0, 7) != "RARCHDB") throw new InvalidDataException("Not a list of games."); var c = new Catalog(); int at = 16; var pool = new Dictionary<string, string>(); string one(string s) { if (string.IsNullOrWhiteSpace(s)) return null; if (!pool.TryGetValue(s, out var t)) pool[s] = t = s; return t; }
      try {
        while (Value(b, ref at, 0) is Dictionary<string, object> d) {
          string str(string k) => d.TryGetValue(k, out var v) ? v is byte[] x ? Encoding.UTF8.GetString(x).TrimEnd('\0') : v as string : null; int num(string k) => d.TryGetValue(k, out var v) && v is long n && n > 0 && n < 100000 ? (int)n : 0; var e = new Entry { Name = str("name"), Description = str("description"), Genre = one(str("genre")), Developer = one(str("developer")), Publisher = one(str("publisher")), Region = one(str("region")), Languages = one(str("language")), Serial = str("serial"), Year = num("releaseyear"), Month = num("releasemonth"), Users = num("users") };
          if (string.IsNullOrWhiteSpace(e.Name)) continue; if (string.IsNullOrWhiteSpace(e.Description) || e.Description.Length < 20 || Names.Key(e.Description) == Names.Key(e.Name)) e.Description = null; if (e.Year < 1950 || e.Year > DateTime.UtcNow.Year + 1) e.Year = 0; if (e.Month > 12) e.Month = 0; if (d.TryGetValue("crc", out var h) && h is byte[] y && y.Length == 4) e.Crc = BitConverter.ToString(y).Replace("-", ""); c.Add(e);
        }
      } catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException || e is OverflowException) { throw new InvalidDataException("The list is damaged.", e); }
      if (c.Entries.Count == 0) throw new InvalidDataException("The list is empty."); return c;
    }
    public void Add(Entry e) { Entries.Add(e); Put(name, e.Name, e); Put(title, Names.Key(e.Name), e); if (e.Crc != null) Put(crc, e.Crc, e); if (e.Serial != null) foreach (var s in Keys(e.Serial)) Put(serial, s, e); }
    static void Put(Dictionary<string, List<Entry>> d, string k, Entry e) { if (k == "") return; if (!d.TryGetValue(k, out var l)) d[k] = l = new List<Entry>(1); l.Add(e); }

    /// <summary>MessagePack, as far as RetroArch uses it. Null at the end of the list.</summary>
    static object Value(byte[] b, ref int at, int depth) {
      if (depth > 6) throw new ArgumentException("Too deep."); int c = b[at++]; if (c < 0x80) return (long)c; if (c >= 0xE0) return (long)(sbyte)c; if (c < 0x90) return Map(b, ref at, c & 15, depth); if (c < 0xA0) return Array(b, ref at, c & 15, depth); if (c < 0xC0) return Text(b, ref at, c & 31);
      switch (c) {
        case 0xC0: return null; case 0xC2: return 0L; case 0xC3: return 1L; case 0xC4: return Bin(b, ref at, Num(b, ref at, 1)); case 0xC5: return Bin(b, ref at, Num(b, ref at, 2)); case 0xC6: return Bin(b, ref at, Num(b, ref at, 4));
        case 0xCC: return Num(b, ref at, 1); case 0xCD: return Num(b, ref at, 2); case 0xCE: return Num(b, ref at, 4); case 0xCF: return Num(b, ref at, 8); case 0xD0: return (long)(sbyte)Num(b, ref at, 1); case 0xD1: return (long)(short)Num(b, ref at, 2); case 0xD2: return (long)(int)Num(b, ref at, 4); case 0xD3: return Num(b, ref at, 8);
        case 0xD9: return Text(b, ref at, Num(b, ref at, 1)); case 0xDA: return Text(b, ref at, Num(b, ref at, 2)); case 0xDB: return Text(b, ref at, Num(b, ref at, 4)); case 0xDC: return Array(b, ref at, Num(b, ref at, 2), depth); case 0xDD: return Array(b, ref at, Num(b, ref at, 4), depth); case 0xDE: return Map(b, ref at, Num(b, ref at, 2), depth); case 0xDF: return Map(b, ref at, Num(b, ref at, 4), depth); default: throw new ArgumentException("Unknown value.");
      }
    }
    static long Num(byte[] b, ref int at, int n) { long v = 0; while (n-- > 0) v = v << 8 | b[at++]; return v; }
    static int Room(byte[] b, int at, long n) => n < 0 || n > b.Length - at ? throw new ArgumentException("Cut short.") : (int)n;
    static string Text(byte[] b, ref int at, long n) { int k = Room(b, at, n); var s = Encoding.UTF8.GetString(b, at, k); at += k; return s; }
    static byte[] Bin(byte[] b, ref int at, long n) { int k = Room(b, at, n); var r = new byte[k]; Buffer.BlockCopy(b, at, r, 0, k); at += k; return r; }
    static object Array(byte[] b, ref int at, long n, int depth) { int k = Room(b, at, n); var r = new List<object>(); while (k-- > 0) r.Add(Value(b, ref at, depth + 1)); return r; }
    static object Map(byte[] b, ref int at, long n, int depth) { int k = Room(b, at, n); var r = new Dictionary<string, object>(); while (k-- > 0) { var key = Value(b, ref at, depth + 1); var v = Value(b, ref at, depth + 1); if (key is string s) r[s] = v; } return r; }

    // ---- matching ----
    static string Norm(string s) => Regex.Replace(s.ToUpperInvariant(), "[^A-Z0-9]", "");
    /// <summary>Every way a number is written: with a disc number or edition behind it, or only the four letters in the middle that Nintendo puts in the game.</summary>
    static IEnumerable<string> Keys(string s) {
      s = s.Trim().ToUpperInvariant(); if (s.Contains("?") || Regex.IsMatch(s, @"\A[0\W]*\z")) yield break; int cut = s.IndexOf('/'); if (cut > 3) s = s.Substring(0, cut); yield return Norm(s); var m = Regex.Match(s, @"\A([A-Z]{4}-\d{5})-\d{1,2}\z"); if (m.Success) yield return Norm(m.Groups[1].Value);
      m = Regex.Match(s, @"\A(?:DL-DOL|DOL|RVL|NTR|TWL|NUS|(?:CTR|KTR|WUP)-[A-Z])-([A-Z0-9]{4})(?:-|\z)"); if (m.Success) yield return "*" + m.Groups[1].Value; else if (Regex.IsMatch(s, @"\A[A-Z0-9]{4}(?:[A-Z0-9]{2})?\z") && s.Any(char.IsLetter)) yield return "*" + s.Substring(0, 4);
    }
    /// <summary>The entry for a game, or null. Only "title" is a guess. A checksum or number that several different games share proves nothing, so those are skipped.</summary>
    public Entry Find(Game g, out string how) {
      string key = Names.Key(g.full ?? g.title ?? ""), bare = Path.GetFileNameWithoutExtension(g.path ?? ""); how = "sum"; if (g.crc != null && crc.TryGetValue(g.crc, out var l)) return Best(l, bare); how = "number";
      if (!string.IsNullOrEmpty(g.serial) && !Changed(g)) foreach (var k in Keys(g.serial)) if (serial.TryGetValue(k, out l)) { var titles = l.Select(e => Names.Key(e.Name)).Distinct().ToList(); if (titles.Count == 1) return Best(l, bare); if (titles.Contains(key)) return Best(l.Where(e => Names.Key(e.Name) == key), bare); }
      how = g.crc == null || g.system == "3ds" ? "number" : "sum"; if (g.full != null && name.TryGetValue(g.full, out l)) return Best(l, bare); how = "title"; return key != "" && title.TryGetValue(key, out l) ? Best(l, bare) : null;
    }
    /// <summary>A cartridge with a checksum that no list knows is a hack, a translation or a bad copy. It still carries the number of the original, so that proves nothing. 3DS lists count encrypted copies, so their checksums never fit.</summary>
    public static bool Changed(Game g) => g.crc != null && g.system != "3ds" && g.Console?.Disc == false;
    static Entry Best(IEnumerable<Entry> l, string bare) => l.OrderByDescending(e => e.Region != null && e.Region.Split('/').Any(r => Regex.IsMatch(bare, @"[\(\[,]\s*" + Regex.Escape(r.Trim()) + @"\s*[\)\],]", RegexOptions.IgnoreCase))).ThenByDescending(e => e.Filled).First();
    public Entry Named(string n) => n != null && name.TryGetValue(n, out var l) ? Best(l, "") : null;
    /// <summary>What an entry says. What it leaves out comes from the same game in another country, except the date and region, which differ.</summary>
    public Dictionary<string, string> Tell(Entry e, bool guess) {
      var also = title.TryGetValue(Names.Key(e.Name), out var l) ? l.OrderByDescending(x => x.Filled).ToList() : new List<Entry>(); string any(Func<Entry, string> f) => f(e) ?? also.Select(f).FirstOrDefault(v => v != null); var d = new Dictionary<string, string>(); void put(string k, string v) { if (!string.IsNullOrWhiteSpace(v)) d[k] = v.Trim(); }
      put("description", any(x => x.Description)); put("developer", any(x => x.Developer)); put("publisher", any(x => x.Publisher)); put("genre", any(x => x.Genre)); int u = e.Users > 0 ? e.Users : also.Select(x => x.Users).FirstOrDefault(x => x > 0); put("players", u > 0 ? u.ToString() : null); if (e.Year > 0) put("released", e.Year + (e.Month > 0 ? "-" + e.Month.ToString("00") : ""));
      if (!guess) { put("region", e.Region); put("languages", e.Languages?.Replace(" / ", ", ")); } return d;
    }
    /// <summary>For picking the right game by hand. Every word has to be there; names that start with it come first.</summary>
    public List<string> Search(string text, int most = 60) { var q = Names.Key(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (q.Length == 0) return new List<string>(); string first = string.Join(" ", q); return title.Where(t => q.All(t.Key.Contains)).OrderBy(t => t.Key == first ? 0 : t.Key.StartsWith(first) ? 1 : 2).ThenBy(t => t.Key).SelectMany(t => t.Value.Select(e => e.Name).Distinct().OrderBy(n => n)).Take(most).ToList(); }
  }

  /// <summary>Keeps the lists on disk and renews them once a month. Without internet the old ones stay in use.</summary>
  public class Catalogs {
    public static string Server = "https://raw.githubusercontent.com/libretro/libretro-database/master/rdb/"; readonly string dir; public Catalogs(string dir) { this.dir = dir; }
    static readonly HashSet<string> without = new HashSet<string> { "ps4" }; public static bool Has(GameSystem s) => s != null && !without.Contains(s.Id);
    string FileOf(GameSystem s) => Path.Combine(dir, s.Id + ".rdb");
    /// <summary>Which copy of the list is here. Goes into the stamp of every game that was matched with it.</summary>
    public string Edition(GameSystem s) { var f = FileOf(s); return File.Exists(f) ? File.GetLastWriteTimeUtc(f).Ticks.ToString("x") : ""; }
    /// <summary>True when there is a usable list, new or old.</summary>
    public async Task<bool> Renew(GameSystem s, CancellationToken stop) {
      if (!Has(s)) return false; string f = FileOf(s), part = f + ".part"; if (File.Exists(f) && File.GetLastWriteTimeUtc(f) > DateTime.UtcNow.AddDays(-30)) return true;
      try { Directory.CreateDirectory(dir); await Net.Download(Server + Uri.EscapeDataString(s.List) + ".rdb", part, 0, null, null, stop).ConfigureAwait(false); await Task.Run(() => Catalog.Read(File.ReadAllBytes(part)), stop).ConfigureAwait(false); File.SetLastWriteTimeUtc(part, DateTime.UtcNow); if (File.Exists(f)) File.Delete(f); File.Move(part, f); return true; }
      catch (Exception e) when (e is Problem || e is IOException || e is UnauthorizedAccessException || e is InvalidDataException) { try { File.Delete(part); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { } return File.Exists(f); }
    }
    public Catalog Load(GameSystem s) { try { var f = FileOf(s); return File.Exists(f) ? Catalog.Read(File.ReadAllBytes(f)) : null; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException) { return null; } }
  }

  /// <summary>Matches a whole library. Works on copies, off the screen's thread.</summary>
  public static class Matching {
    public static string Stamp(Game g, string edition) => string.Join("|", g.system, g.crc, g.serial, g.full, g.full == null ? Names.Key(g.title ?? "") : "", edition);
    static string Same(string stamp) => stamp.Substring(0, Math.Max(0, stamp.LastIndexOf('|')));
    /// <summary>What changed. The user's own words and choices stay as they are.</summary>
    public static Dictionary<string, About> Run(GameSystem s, IEnumerable<Game> games, IDictionary<string, About> now, Func<Catalog> load, string edition, CancellationToken stop) {
      var r = new Dictionary<string, About>(); Catalog c = null; bool tried = false;
      foreach (var g in games) {
        stop.ThrowIfCancellationRequested(); now.TryGetValue(g.id, out var a); string stamp = Stamp(g, edition); if (a != null && a.stamp == stamp) continue; if (!tried) { c = load(); tried = true; } if (c == null && edition != "") stamp += "!"; /* the list couldn't be read, so it's tried again next time */ bool renamed = a?.stamp != null && Same(a.stamp) != Same(stamp); bool other = a?.stamp != null && a.stamp.Split('|')[0] != g.system; a = a?.Copy() ?? new About(); if (other) { a.list = a.web = null; a.how = a.webHow = a.entry = a.page = a.link = a.asked = null; a.none = false; a.pictures = null; } else if (renamed && a.webHow != "user") { a.web = null; a.webHow = a.page = a.link = a.site = a.asked = null; a.pictures = null; }
        a.stamp = stamp; a.path = g.path; a.file = Newer.Inside(g); if (a.none) { r[g.id] = a; continue; }
        if (c != null && !(a.webHow == "user" && a.how != "user")) { string how = "user"; var e = a.how == "user" ? c.Named(a.entry) : c.Find(g, out how); var told = e == null ? null : c.Tell(e, how == "title"); if (e != null && (how != "title" || told.Count > 0)) { a.list = told; a.how = how; a.entry = e.Name; } else if (a.how != "user") { a.list = null; a.how = a.entry = null; } } r[g.id] = a;
      }
      return r;
    }
  }

  /// <summary>Wikipedia's text (CC BY-SA 4.0) and Wikidata's facts (CC0), for what the lists don't have. Only the title of the game and the name of the console are sent.</summary>
  public static class Wiki {
    public static string Pages = "https://en.wikipedia.org/w/api.php", Data = "https://www.wikidata.org/w/api.php"; static readonly SemaphoreSlim turn = new SemaphoreSlim(1); static DateTime next; public static int Pause = 400;
    static readonly Dictionary<string, string> consoles = "nes Q172742 fds Q135321 snes Q183259 n64 Q184839 gc Q182172 wii Q8079 wiiu Q56942 gb Q186437 gbc Q203992 gba Q188642 nds Q170323 3ds Q203597 vb Q164651 sg1000 Q1136956 sms Q209868 md Q10676 s32x Q1063978 gg Q751719 segacd Q1047516 saturn Q200912 dc Q184198 psx Q10677 ps2 Q10680 ps3 Q10683 ps4 Q5014725 psp Q170325 vita Q188808 xbox Q132020 xbox360 Q48263 a2600 Q206261 a7800 Q753600 lynx Q753657 pce Q1057377 pcecd Q1057377 ngp Q1977455 ws Q1065792".Split(' ').Select((x, i) => new { x, i }).GroupBy(x => x.i / 2).ToDictionary(g => g.First().x, g => g.Last().x);
    public static string Item(string system) => system != null && consoles.TryGetValue(system, out var q) ? q : null;
    public class Hit { public string Title, Item, Text, Link; }

    /// <summary>One question at a time and never more than two or three a second, which is well inside what Wikimedia asks for.</summary>
    static async Task<Dictionary<string, object>> Ask(string server, string q, CancellationToken stop) {
      await turn.WaitAsync(stop).ConfigureAwait(false); try { var wait = next - DateTime.UtcNow; if (wait > TimeSpan.Zero) await Task.Delay(wait, stop).ConfigureAwait(false); next = DateTime.UtcNow.AddMilliseconds(Pause); var t = await Net.Text(server + "?format=json&" + q, stop, 16 << 20).ConfigureAwait(false); try { var o = Store.Json.DeserializeObject(t) as Dictionary<string, object>; if (o == null || o.ContainsKey("error")) throw new Problem("Wikipedia couldn't answer just now."); return o; } catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { throw new Problem("Wikipedia gave no answer that makes sense.", e); } } finally { turn.Release(); }
    }
    static object At(object o, params string[] path) { foreach (var p in path) o = o is Dictionary<string, object> d && d.TryGetValue(p, out var v) ? v : null; return o; }
    public static async Task<List<Hit>> Search(string title, GameSystem s, CancellationToken stop) {
      var o = await Ask(Pages, "action=query&generator=search&gsrlimit=8&prop=extracts%7Cpageprops%7Cinfo&inprop=url&exintro=1&explaintext=1&exlimit=8&ppprop=wikibase_item&gsrsearch=" + Uri.EscapeDataString(Clean(title) + " " + s.Name + " video game"), stop).ConfigureAwait(false);
      return (At(o, "query", "pages") as Dictionary<string, object> ?? new Dictionary<string, object>()).Values.OrderBy(p => At(p, "index") as int? ?? 99).Select(p => new Hit { Title = At(p, "title") as string, Item = At(p, "pageprops", "wikibase_item") as string, Text = Short(At(p, "extract") as string), Link = At(p, "fullurl") as string }).Where(h => h.Title != null && h.Item != null && Regex.IsMatch(h.Item, @"\AQ\d+\z")).ToList();
    }
    static string Clean(string t) { t = Regex.Replace(Names.Pretty(t), @"[\\/:""\r\n]+", " "); return t.Length > 120 ? t.Substring(0, 120) : t; }
    /// <summary>The first few sentences.</summary>
    public static string Short(string t) { if (string.IsNullOrWhiteSpace(t)) return null; t = Regex.Replace(t, @"\s+", " ").Trim(); if (t.Length <= 700) return t; int i = t.LastIndexOf(". ", 700); return i > 200 ? t.Substring(0, i + 1) : t.Substring(0, 700).TrimEnd() + "…"; }

    /// <summary>Only a page about a video game with this very name, on this very console, counts. Null when there is none.</summary>
    public static async Task<Hit> Find(string title, GameSystem s, Dictionary<string, string> into, CancellationToken stop) {
      string q = Item(s.Id), key = Names.Key(title); if (q == null || key == "") return null; var hits = await Search(title, s, stop).ConfigureAwait(false); if (hits.Count == 0) return null; var all = await Facts(hits.Select(h => h.Item), stop).ConfigureAwait(false);
      var hit = hits.FirstOrDefault(h => all.TryGetValue(h.Item, out var x) && Ids(x, "P31").Contains("Q7889") && Ids(x, "P400").Contains(q) && new[] { h.Title }.Concat(Called(x)).Any(n => Names.Key(n) == key)); if (hit == null) return null; await Fill(hit, all[hit.Item], q, into, stop).ConfigureAwait(false); return hit;
    }
    /// <summary>For a page the user picked.</summary>
    public static async Task Tell(Hit h, GameSystem s, Dictionary<string, string> into, CancellationToken stop) { var all = await Facts(new[] { h.Item }, stop).ConfigureAwait(false); all.TryGetValue(h.Item, out var x); await Fill(h, x, Item(s.Id), into, stop).ConfigureAwait(false); }
    static async Task<Dictionary<string, object>> Facts(IEnumerable<string> items, CancellationToken stop) => At(await Ask(Data, "action=wbgetentities&props=claims%7Clabels%7Caliases&languages=en%7Cmul&ids=" + string.Join("%7C", items.Distinct()), stop).ConfigureAwait(false), "entities") as Dictionary<string, object> ?? new Dictionary<string, object>();
    static IEnumerable<object> List(object o) => o as object[] ?? new object[0];
    static IEnumerable<string> Called(object x) => new[] { "en", "mul" }.SelectMany(l => new[] { At(x, "labels", l, "value") as string }.Concat(List(At(x, "aliases", l)).Select(a => At(a, "value") as string))).Where(n => n != null);
    static IEnumerable<object> Claims(object x, string p) { var l = List(At(x, "claims", p)).Where(c => At(c, "rank") as string != "deprecated").ToList(); return l.OrderBy(c => At(c, "rank") as string == "preferred" ? 0 : 1); }
    static List<string> Ids(object x, string p) => Claims(x, p).Select(c => At(c, "mainsnak", "datavalue", "value", "id") as string).Where(i => i != null).ToList();
    static async Task Fill(Hit h, object x, string console, Dictionary<string, string> d, CancellationToken stop) {
      if (h.Text != null) d["description"] = h.Text; List<string> dev = Ids(x, "P178").Take(3).ToList(), pub = Ids(x, "P123").Take(3).ToList(), gen = Ids(x, "P136").Take(4).ToList(); var need = dev.Concat(pub).Concat(gen).Distinct().ToList();
      if (need.Count > 0) { var n = At(await Ask(Data, "action=wbgetentities&props=labels&languages=en%7Cmul&ids=" + string.Join("%7C", need), stop).ConfigureAwait(false), "entities"); string names(List<string> l) { var v = l.Select(i => (At(n, i, "labels", "en", "value") ?? At(n, i, "labels", "mul", "value")) as string).Where(v2 => v2 != null).Distinct().ToList(); return v.Count == 0 ? null : string.Join(" / ", v); } void put(string k, string v) { if (v != null) d[k] = v; } put("developer", names(dev)); put("publisher", names(pub)); var g = names(gen); put("genre", g == null ? null : Kinds(g)); }
      // The date for this console when it's there, otherwise the first one.
      var dates = Claims(x, "P577").Select(c => new { t = Time(c), mine = List(At(c, "qualifiers", "P400")).Any(q => At(q, "datavalue", "value", "id") as string == console) }).Where(c => c.t != null).ToList(); var at = (dates.Any(c => c.mine) ? dates.Where(c => c.mine) : dates).Select(c => c.t).OrderBy(t => t.Substring(0, 4)).ThenBy(t => t.Length > 4 ? t : t + "-99").FirstOrDefault(); // Wikidata sometimes only knows a later release. The page itself says the year in its name or first line.
      var says = Regex.Match(h.Title, @"\(((?:19|20)\d\d) video game\)"); if (!says.Success) says = Regex.Match(h.Text ?? "", @"\A[^.]{1,120}? is an? ((?:19|20)\d\d) "); if (says.Success && !(at ?? "").StartsWith(says.Groups[1].Value)) at = says.Groups[1].Value; if (at != null) d["released"] = at;
      var most = Claims(x, "P1873").Select(c => (At(c, "mainsnak", "datavalue", "value", "amount") as string)?.TrimStart('+')).FirstOrDefault(v => v != null && Regex.IsMatch(v, @"\A[1-9]\d{0,2}\z")); var mode = Ids(x, "P404"); if (most != null) d["players"] = most; else if (mode.Count == 1 && mode[0] == "Q208850") d["players"] = "1";
    }
    /// <summary>Wikidata also files settings and themes under genre. Only real ones are kept.</summary>
    public static string Kinds(string g) { var l = g.Split(new[] { " / " }, StringSplitOptions.None).Select(About.Genre).Where(x => real.IsMatch(x)).Distinct().Take(3).ToList(); return l.Count == 0 ? null : string.Join(" / ", l); }
    static readonly Regex real = new Regex(@"action|adventure|role-playing|platform|puzzle|rac(?:e|ing)|shoot|strateg|tactic|simulat|sport|football|soccer|tennis|golf|wrestling|fight|beat|hack and slash|horror|stealth|survival|music|rhythm|danc|party|pinball|roguelike|roguelite|metroidvania|visual novel|board|card|quiz|educat|sandbox|open world|run and gun|tower defen|compilation|vehic|flight|management|mahjong|casino|maze|breakout", RegexOptions.IgnoreCase);
    static string Time(object claim) { var v = At(claim, "mainsnak", "datavalue", "value"); var m = Regex.Match(At(v, "time") as string ?? "", @"\A\+(\d{4})-(\d\d)-(\d\d)T"); int p = At(v, "precision") as int? ?? 0; return !m.Success || p < 9 ? null : m.Groups[1].Value + (p > 9 && m.Groups[2].Value != "00" ? "-" + m.Groups[2].Value + (p > 10 && m.Groups[3].Value != "00" ? "-" + m.Groups[3].Value : "") : ""); }
  }
}
