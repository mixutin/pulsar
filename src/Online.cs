using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Pulsar {
  /// <summary>Keeps the public title lists on disk and gives them to the scanner.</summary>
  public class TitleLists {
    public static string Server = "https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/";
    readonly string dir; readonly Dictionary<string, Titles> loaded = new Dictionary<string, Titles>(); readonly bool online; readonly HashSet<string> failed = new HashSet<string>();
    public TitleLists(string dir, bool online) { this.dir = dir; this.online = online; }
    public bool Failed => failed.Count > 0;
    /// <summary>Runs on the scanner's thread. Without internet the app just uses file names.</summary>
    public Titles For(GameSystem s) {
      if (s.ListGroup == "") return null; if (loaded.TryGetValue(s.Id, out var t)) return t; string file = Path.Combine(dir, s.Id + ".dat");
      try {
        bool old = !File.Exists(file) || File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-30);
        if (online && old) try { var text = Net.Text(Server + s.ListGroup + "/" + Uri.EscapeDataString(s.List) + ".dat", CancellationToken.None).GetAwaiter().GetResult(); Directory.CreateDirectory(dir); File.WriteAllText(file + ".part", text); if (File.Exists(file)) File.Delete(file); File.Move(file + ".part", file); } catch (Problem) { failed.Add(s.Id); }
        if (online && File.Exists(file)) using (var r = new StreamReader(file)) t = Titles.Parse(r);
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
      return loaded[s.Id] = t;
    }
  }

  /// <summary>
  /// Cover art. First the user's own pictures and the ones their RetroArch already has. Then IGDB, which is free for non-commercial apps and allows keeping
  /// copies, but only with the user's own free key. Everything else gets a cover drawn by the app.
  /// </summary>
  public class Covers {
    readonly string dir; public Covers(string dir) { this.dir = dir; }
    static readonly string[] types = { ".png", ".jpg", ".jpeg" };
    /// <summary>A picture that's already on this PC, or null.</summary>
    public string Local(Game g, IEnumerable<Installed> emulators) {
      if (g.cover != null && File.Exists(g.cover)) return g.cover; string folder = Path.GetDirectoryName(g.path), bare = Path.GetFileNameWithoutExtension(g.path);
      foreach (var d in new[] { folder, Path.Combine(folder, "covers"), Path.Combine(folder, "images"), Path.Combine(folder, "boxart") }) foreach (var t in types) { var f = Path.Combine(d, bare + t); if (File.Exists(f)) return f; }
      if (g.Console != null) foreach (var i in emulators.Where(i => i.id == "retroarch")) foreach (var n in new[] { g.full, bare }.Where(n => n != null)) { var f = Path.Combine(Thumbs(i), g.Console.List, "Named_Boxarts", Regex.Replace(n, "[&*/:`<>?\\\\|\"]", "_") + ".png"); if (File.Exists(f)) return f; }
      return Mine(g);
    }
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, Tuple<DateTime, string>> thumbs = new System.Collections.Concurrent.ConcurrentDictionary<string, Tuple<DateTime, string>>();
    /// <summary>Remembered for a few seconds, so thousands of games don't read the settings file thousands of times.</summary>
    string Thumbs(Installed i) { if (!thumbs.TryGetValue(i.exe, out var t) || DateTime.UtcNow - t.Item1 > TimeSpan.FromSeconds(5)) thumbs[i.exe] = t = Tuple.Create(DateTime.UtcNow, Folders.Retro(i, "thumbnails_directory", "thumbnails")); return t.Item2; }
    /// <summary>The console's own small picture, for games without a real cover.</summary>
    public string Icon(Game g) => Newer.Icon(g, dir);
    string Mine(Game g) { var f = Path.Combine(dir, g.id + ".jpg"); return File.Exists(f) ? f : null; }
    /// <summary>Copies the picture the user picked, so it stays when the original goes.</summary>
    public string Keep(Game g, string picture) { Directory.CreateDirectory(dir); string to; int n = 0; do to = Path.Combine(dir, g.id + "-own" + (n++ == 0 ? "" : n.ToString()) + Path.GetExtension(picture).ToLowerInvariant()); while (File.Exists(to)); File.Copy(picture, to); return to; }

    // ---- IGDB ----
    public static string Login = "https://id.twitch.tv/oauth2/token", Api = "https://api.igdb.com/v4/games", Images = "https://images.igdb.com/igdb/image/upload/t_cover_big_2x/", Shots = "https://images.igdb.com/igdb/image/upload/t_screenshot_med/"; string token; DateTime until, next;
    static readonly byte[] salt = Encoding.ASCII.GetBytes("Mixutin Pulsar");
    public static string Lock(string secret) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), salt, DataProtectionScope.CurrentUser));
    public static string Unlock(string locked) { try { return locked == null ? null : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(locked), salt, DataProtectionScope.CurrentUser)); } catch (Exception e) when (e is CryptographicException || e is FormatException) { return null; } }
    public static string Query(Game g) => "fields name,alternative_names.name,cover.image_id; search \"" + Regex.Replace(Names.Pretty(g.full ?? g.title), "[\"\\\\;\r\n]", " ") + "\"; where platforms = (" + g.Console.Igdb + (g.system == "ngp" ? ",119" : g.system == "ws" ? ",123" : g.system == "nes" ? ",99" : g.system == "snes" ? ",58" : "") + ") & cover != null; limit 20;";
    /// <summary>Asks for everything but the cover, and brings a few screenshots. The address of the page, its title and the pictures, or null.</summary>
    public async Task<Tuple<string, string, List<string>>> Tell(Game g, string id, string secret, Dictionary<string, string> into, CancellationToken stop) {
      if (g.Console == null) return null; string q = Query(g).Replace("fields name,alternative_names.name,cover.image_id;", "fields name,alternative_names.name,url,summary,first_release_date,genres.name,involved_companies.developer,involved_companies.publisher,involved_companies.company.name,screenshots.image_id;").Replace(" & cover != null", ""); var x = Choose(await Question(q, id, secret, stop).ConfigureAwait(false), g.full ?? g.title, d => true); if (x == null) return null;
      object of(object o, string k) => o is Dictionary<string, object> d && d.TryGetValue(k, out var v) ? v : null; IEnumerable<object> l(object o) => o as object[] ?? new object[0]; string join(IEnumerable<object> n) { var v = n.OfType<string>().Distinct().Take(4).ToList(); return v.Count == 0 ? null : string.Join(" / ", v); } void put(string k, string v) { if (!string.IsNullOrWhiteSpace(v)) into[k] = v.Trim(); }
      put("description", Wiki.Short(of(x, "summary") as string)); put("genre", join(l(of(x, "genres")).Select(n => of(n, "name") is string s ? (object)About.Genre(s) : null))); foreach (var role in new[] { "developer", "publisher" }) put(role, join(l(of(x, "involved_companies")).Where(c => of(c, role) as bool? == true).Select(c => of(of(c, "company"), "name")))); try { if (of(x, "first_release_date") is object day) put("released", new DateTime(1970, 1, 1).AddSeconds(Convert.ToInt64(day)).ToString("yyyy-MM-dd")); } catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException) { }
      var pics = new List<string>(); foreach (var shot in l(of(x, "screenshots")).Select(s => of(s, "image_id") as string).Where(s => s != null && Regex.IsMatch(s, @"\A[a-z0-9]{3,40}\z")).Take(4)) { var f = Path.Combine(dir, g.id + "-shot" + (pics.Count + 1) + ".jpg"); Directory.CreateDirectory(dir); try { await Net.Download(Shots + shot + ".jpg", f, 0, null, null, stop).ConfigureAwait(false); pics.Add(f); } catch (Problem) { /* a missing picture is no reason to lose the rest */ } }
      string url = of(x, "url") as string; return Tuple.Create(url != null && url.StartsWith("https://www.igdb.com/") ? url : "https://www.igdb.com/", of(x, "name") as string, pics);
    }
    /// <summary>Only a title that really is the same counts. A wrong cover is worse than none.</summary>
    public static string Pick(string json, string title) => Choose(json, title, x => Image(x) != null) is Dictionary<string, object> d ? Image(d) : null;
    static string Image(Dictionary<string, object> x) => x.TryGetValue("cover", out var c) && c is Dictionary<string, object> d && d.TryGetValue("image_id", out var id) && id is string s && Regex.IsMatch(s, @"\A[a-z0-9]{3,40}\z") ? s : null;
    static Dictionary<string, object> Choose(string json, string title, Func<Dictionary<string, object>, bool> ok) {
      object o; try { o = Store.Json.DeserializeObject(json); } catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { return null; } string key = Names.Key(title); if (key == "") return null;
      foreach (var x in (o as object[] ?? new object[0]).OfType<Dictionary<string, object>>()) {
        var names = new List<string> { x.TryGetValue("name", out var n) ? n as string : null }; if (x.TryGetValue("alternative_names", out var alt) && alt is object[] l) names.AddRange(l.OfType<Dictionary<string, object>>().Select(a => a.TryGetValue("name", out var v) ? v as string : null));
        if (names.Any(s => s != null && Names.Key(s) == key) && ok(x)) return x;
      }
      return null;
    }
    async Task<string> Question(string query, string id, string secret, CancellationToken stop) {
      if (token == null || DateTime.UtcNow > until) await SignIn(id, secret, stop).ConfigureAwait(false);
      var wait = next - DateTime.UtcNow; if (wait > TimeSpan.Zero) await Task.Delay(wait, stop).ConfigureAwait(false); next = DateTime.UtcNow.AddMilliseconds(300); // IGDB allows 4 questions a second
      var q = new HttpRequestMessage(HttpMethod.Post, Api) { Content = new StringContent(query, Encoding.UTF8, "text/plain") }; q.Headers.Add("Client-ID", id); q.Headers.Add("Authorization", "Bearer " + token); q.Headers.Add("Accept", "application/json"); using (var r = await Net.Send(q, stop).ConfigureAwait(false)) return await Net.Read(r, stop).ConfigureAwait(false);
    }
    public async Task<string> Fetch(Game g, string id, string secret, CancellationToken stop) {
      if (g.Console == null) return null; var pic = Pick(await Question(Query(g), id, secret, stop).ConfigureAwait(false), g.full ?? g.title); if (pic == null) return null;
      Directory.CreateDirectory(dir); var f = Path.Combine(dir, g.id + ".jpg"); await Net.Download(Images + pic + ".jpg", f + ".part", 0, null, null, stop).ConfigureAwait(false); if (File.Exists(f)) File.Delete(f); File.Move(f + ".part", f); return f;
    }
    /// <summary>Also used to test a key from Settings.</summary>
    public async Task SignIn(string id, string secret, CancellationToken stop) {
      var q = new HttpRequestMessage(HttpMethod.Post, Login) { Content = new FormUrlEncodedContent(new Dictionary<string, string> { { "client_id", id }, { "client_secret", secret }, { "grant_type", "client_credentials" } }) }; string t;
      try { using (var r = await Net.Send(q, stop).ConfigureAwait(false)) t = await Net.Read(r, stop).ConfigureAwait(false); } catch (Problem p) when (p.Message.Contains("error 4")) { throw new Problem("Twitch didn't accept this key. Check both parts.", p); }
      var o = Store.Json.DeserializeObject(t) as Dictionary<string, object>; token = o != null && o.TryGetValue("access_token", out var a) ? a as string : null; if (token == null) throw new Problem("Twitch gave no answer that makes sense."); until = DateTime.UtcNow.AddSeconds(Convert.ToDouble(o.TryGetValue("expires_in", out var e) ? e : 3600) - 60);
    }
  }
}
