using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Pulsar {
  public class Release { public string Version, Url, Sha256, File; public long Size; }

  public static class Net {
    /// <summary>Only the tests turn this on, to use a server on this PC without https.</summary>
    public static bool AllowLocal;
    static readonly HttpClient http = Make();
    static HttpClient Make() { var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(60) }; c.DefaultRequestHeaders.UserAgent.ParseAdd("Mixutin-Pulsar/" + AppInfo.Version + " (https://github.com/mixutin/pulsar)"); return c; }
    static void Safe(Uri u) { if (u.Scheme != "https" && !(AllowLocal && u.IsLoopback)) throw new Problem("The download wasn't over a secure connection, so it was stopped."); }
    public static async Task<HttpResponseMessage> Send(HttpRequestMessage q, CancellationToken stop) {
      Safe(q.RequestUri); HttpResponseMessage r; for (int hop = 0; ; hop++) {
      try { r = await http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false); } catch (HttpRequestException e) { throw new Problem("No connection to " + q.RequestUri.Host + ".", e); } catch (OperationCanceledException e) when (!stop.IsCancellationRequested) { throw new Problem(q.RequestUri.Host + " didn't answer in time.", e); }
      // Every stop on the way has to be secure, not only the last one.
      try { if (r.IsSuccessStatusCode) return r; int c = (int)r.StatusCode; if (c >= 301 && c <= 308 && c != 304 && r.Headers.Location != null && q.Method == HttpMethod.Get && hop < 5) { q = new HttpRequestMessage(HttpMethod.Get, new Uri(q.RequestUri, r.Headers.Location)); Safe(q.RequestUri); r.Dispose(); continue; } throw new Problem(c == 403 && q.RequestUri.Host == "api.github.com" || c == 429 ? (q.RequestUri.Host.EndsWith("github.com") ? "GitHub" : q.RequestUri.Host) + " has had enough questions from this connection for now. Try again in an hour." : q.RequestUri.Host + " answered with error " + c + "."); } catch { r.Dispose(); throw; }
      }
    }
    public static async Task<string> Text(string url, CancellationToken stop, int max = 32 << 20) {
      using (var r = await Send(new HttpRequestMessage(HttpMethod.Get, url), stop).ConfigureAwait(false)) return await Read(r, stop, max).ConfigureAwait(false);
    }
    /// <summary>The text of an answer, with a limit on its size and on how long it may stand still.</summary>
    public static async Task<string> Read(HttpResponseMessage r, CancellationToken stop, int max = 16 << 20) { using (var s = await r.Content.ReadAsStreamAsync().ConfigureAwait(false)) { var o = new MemoryStream(); await Copy(s, o, max, null, 0, stop).ConfigureAwait(false); return Encoding.UTF8.GetString(o.ToArray()); } }
    static async Task<long> Copy(Stream s, Stream o, long max, IProgress<double> progress, long size, CancellationToken stop) {
      var b = new byte[1 << 17]; long n = 0; while (true) {
        var read = s.ReadAsync(b, 0, b.Length, stop); if (await Task.WhenAny(read, Task.Delay(45000, stop)).ConfigureAwait(false) != read) { stop.ThrowIfCancellationRequested(); throw new Problem("The download stopped moving. Check your connection and try again."); }
        int k; try { k = await read.ConfigureAwait(false); } catch (Exception e) when (e is IOException || e is HttpRequestException) { throw new Problem("The connection broke during the download. Try again.", e); }
        if (k == 0) return n; n += k; if (n > max) throw new Problem("The download was bigger than it should be, so it was stopped."); await o.WriteAsync(b, 0, k, stop).ConfigureAwait(false); if (size > 0) progress?.Report(Math.Min(1, n / (double)size));
      }
    }
    /// <summary>Saves a file and checks its size and, when there is one, its published hash. A file that fails is deleted.</summary>
    public static async Task Download(string url, string file, long size, string sha256, IProgress<double> progress, CancellationToken stop) {
      try {
        using (var r = await Send(new HttpRequestMessage(HttpMethod.Get, url), stop).ConfigureAwait(false)) using (var s = await r.Content.ReadAsStreamAsync().ConfigureAwait(false)) {
          long says = r.Content.Headers.ContentLength ?? 0, want = size > 0 ? size : says; long n; using (var o = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 17, true)) n = await Copy(s, o, want > 0 ? want : 2L << 30, progress, want, stop).ConfigureAwait(false);
          if (want > 0 && n != want) throw new Problem("The download was cut short. Try again.");
        }
        if (sha256 != null && !string.Equals(Hash(file), sha256, StringComparison.OrdinalIgnoreCase)) throw new Problem("The download doesn't match the hash its makers published, so it was thrown away. Try again later.");
      } catch { try { File.Delete(file); } catch (IOException) { } throw; }
    }
    public static string Hash(string file) { using (var f = File.OpenRead(file)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); }
  }

  /// <summary>Asks each project's own release page what's newest.</summary>
  public static class Releases {
    public static string GitHub = "https://api.github.com", Dolphin = "https://dolphin-emu.org/update/latest/beta/", Retro = "https://buildbot.libretro.com";
    public static async Task<Release> Newest(Emulator e, CancellationToken stop) {
      if (!e.CanInstall) throw new Problem(e.Name + " has to come from its own page."); Release r;
      if (e.Source == "dolphin") r = ParseDolphin(await Net.Text(Dolphin, stop).ConfigureAwait(false)); else if (e.Source == "retroarch") r = ParseRetro(await Net.Text(Retro + "/stable/", stop).ConfigureAwait(false));
      else r = ParseGitHub(await Net.Text(GitHub + "/repos/" + e.Source.Substring(7) + "/releases/latest", stop).ConfigureAwait(false), e.Asset, e.Dated);
      if (r != null && e.Hashed && r.Sha256 == null) throw new Problem("The makers of " + e.Name + " usually publish a hash to check the download with, but this one has none. Pulsar leaves it alone. Try again later, or get it from the official page.");
      return r ?? throw new Problem("Couldn't find a Windows version of " + e.Name + " on its release page.");
    }
    static object Get(object o, string k) => o is Dictionary<string, object> d && d.TryGetValue(k, out var v) ? v : null;
    static string Clean(string v) { var m = Regex.Match(v ?? "", @"\d+(?:\.\d+)*(?:-\d+)?[a-z]?"); return m.Success ? m.Value : null; }
    static object Json(string t) { try { return Store.Json.DeserializeObject(t); } catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { return null; } }
    public static Release ParseGitHub(string json, string asset, bool dated = false) {
      var o = Json(json); var tag = Get(o, "tag_name") as string; if (dated) tag = Regex.Match(Get(o, "published_at") as string ?? "", @"\A\d{4}-\d\d-\d\d").Value.Replace("-", ".");
      foreach (var a in Get(o, "assets") as object[] ?? new object[0]) {
        string n = Get(a, "name") as string, url = Get(a, "browser_download_url") as string; if (n == null || url == null || !Regex.IsMatch(n, asset, RegexOptions.IgnoreCase)) continue; string d = Get(a, "digest") as string;
        return new Release { File = n, Url = url, Size = Convert.ToInt64(Get(a, "size") ?? 0), Sha256 = d != null && Regex.IsMatch(d, @"\Asha256:[0-9a-f]{64}\z") ? d.Substring(7) : null, Version = Regex.IsMatch(tag ?? "", @"\Av?\.?\d") ? Clean(tag) : Clean(n.Substring(Math.Max(0, n.IndexOf('v')))) ?? tag };
      }
      return null;
    }
    public static Release ParseDolphin(string json) {
      var o = Json(json); foreach (var a in Get(o, "artifacts") as object[] ?? new object[0]) if (Get(a, "system") as string == "Windows x64" && Get(a, "url") is string url && Regex.IsMatch(url, @"\Ahttps?://[^/]+/.*\.7z\z")) return new Release { Url = url, Version = Get(o, "shortrev") as string, File = url.Split('/').Last() };
      return null;
    }
    public static Release ParseRetro(string html) {
      var v = Regex.Matches(html, @"/stable/(\d+\.\d+(?:\.\d+)?)/").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().OrderBy(x => new Version(x)).LastOrDefault(); return v == null ? null : new Release { Version = v, Url = Retro + "/stable/" + v + "/windows/x86_64/RetroArch.7z", File = "RetroArch.7z" };
    }
    /// <summary>Compares versions like 2.8.2, 0.0.44-20782 and 2609b.</summary>
    public static bool Newer(string a, string b) {
      if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false; List<string> cut(string s) => Regex.Matches(s.ToLowerInvariant(), @"\d+|[a-z]+").Cast<Match>().Select(m => m.Value).ToList(); var x = cut(a); var y = cut(b);
      for (int i = 0; i < Math.Max(x.Count, y.Count); i++) { string p = i < x.Count ? x[i] : "", q = i < y.Count ? y[i] : ""; if (p == q) continue; if (long.TryParse(p == "" ? "0" : p, out var m) && long.TryParse(q == "" ? "0" : q, out var n)) { if (m != n) return m > n; continue; } return string.CompareOrdinal(p, q) > 0; }
      return false;
    }
  }

  /// <summary>Puts emulators in the app's own folder, brings them up to date and takes them away, without touching saves and settings.</summary>
  public class Installer {
    const string ListName = "pulsar-files.json"; readonly string root; public Installer(string root) { this.root = root; }
    public string Dir(Emulator e) => Path.Combine(root, e.Id);
    static readonly HashSet<string> settings = new HashSet<string> { ".cfg", ".ini", ".toml", ".xml", ".json", ".yml", ".yaml", ".txt", ".opt" };

    public async Task<Installed> Install(Emulator e, Release r, IProgress<double> progress, CancellationToken stop) {
      string to = Dir(e), stage = Path.Combine(root, ".new-" + e.Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 8)); NotRunning(e, to);
      try {
        Directory.CreateDirectory(stage);
        string pack = Path.Combine(stage, "pack" + Path.GetExtension(new Uri(r.Url).AbsolutePath).ToLowerInvariant()), x = Path.Combine(stage, "x"); await Net.Download(r.Url, pack, r.Size, r.Sha256, progress, stop).ConfigureAwait(false);
        progress?.Report(-1); await Task.Run(() => Unpack(pack, x, stop), stop).ConfigureAwait(false);
        var exe = Directory.GetFiles(x, "*.exe", SearchOption.AllDirectories).Where(f => e.Exes.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)).OrderBy(f => f.Length).FirstOrDefault() ?? throw new Problem("This download doesn't have " + e.Exes[0] + " in it.");
        stop.ThrowIfCancellationRequested(); NotRunning(e, to); string exeName = Path.GetFileName(exe); await Task.Run(() => Place(Path.GetDirectoryName(exe), to, r.Version, stage)).ConfigureAwait(false);
        foreach (var p in e.Portable) { var f = Path.Combine(to, p); if (p.EndsWith("\\")) Directory.CreateDirectory(f); else if (!File.Exists(f)) File.WriteAllText(f, ""); } FirstSettings(e.Id, to);
        return new Installed { id = e.Id, exe = Path.Combine(to, exeName), version = r.Version, managed = true };
      } catch (UnauthorizedAccessException ex) { throw new Problem("Windows didn't let Pulsar write in " + root + ". Pick another folder in Settings.", ex); } catch (IOException ex) { throw new Problem("Couldn't finish: " + ex.Message, ex); }
      finally { if (!Directory.Exists(Path.Combine(stage, "old"))) Wipe(stage); }
    }

    /// <summary>Unpacks into a new, empty folder and refuses anything that points outside it.</summary>
    public static void Unpack(string pack, string to, CancellationToken stop) {
      Directory.CreateDirectory(to); string inside = Path.GetFullPath(to).TrimEnd('\\') + "\\";
      if (pack.EndsWith(".zip")) {
        try {
          using (var z = ZipFile.OpenRead(pack)) foreach (var e in z.Entries) {
            stop.ThrowIfCancellationRequested(); string f; try { f = Path.GetFullPath(Path.Combine(to, e.FullName)); } catch (Exception x) when (x is ArgumentException || x is NotSupportedException) { throw new Problem("The download has a file name Windows can't use.", x); }
            if (!f.StartsWith(inside, StringComparison.OrdinalIgnoreCase)) throw new Problem("The download tries to write outside its folder, so it was stopped."); if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(f); continue; } Directory.CreateDirectory(Path.GetDirectoryName(f)); e.ExtractToFile(f, false);
          }
        } catch (InvalidDataException x) { throw new Problem("The download is damaged. Try again.", x); }
        return;
      }
      if (!pack.EndsWith(".7z")) throw new Problem("Pulsar can't open this kind of download.");
      // Windows 11 can open .7z by itself with the tar program that comes with it.
      string tar = Path.Combine(Environment.SystemDirectory, "tar.exe"); if (!File.Exists(tar)) throw new Problem("This Windows can't open .7z files. Use the official page instead.");
      using (var p = Process.Start(new ProcessStartInfo(tar, "-xf " + Launcher.Quote(pack) + " -C " + Launcher.Quote(to)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, WorkingDirectory = to })) {
        var err = p.StandardError.ReadToEndAsync(); while (!p.WaitForExit(200)) if (stop.IsCancellationRequested) { try { p.Kill(); p.WaitForExit(3000); } catch (InvalidOperationException) { } stop.ThrowIfCancellationRequested(); }
        if (p.ExitCode != 0) throw new Problem("This Windows couldn't open the .7z download (" + (err.Result ?? "").Split('\n')[0].Trim() + "). Use the official page instead.");
      }
      foreach (var f in Directory.EnumerateFileSystemEntries(to, "*", SearchOption.AllDirectories)) if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) throw new Problem("The download has links to other places in it, so it was stopped.");
    }

    class Listing { public string version { get; set; } /* path, and for settings files the hash they came with */ public Dictionary<string, string> files { get; set; } = new Dictionary<string, string>(); }
    static Listing Read(string dir) { try { var l = Store.Json.Deserialize<Listing>(File.ReadAllText(Path.Combine(dir, ListName))); return l?.files == null ? null : l; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException) { return null; } }
    static bool Changed(string file, string hash) => settings.Contains(Path.GetExtension(file).ToLowerInvariant()) && hash != Net.Hash(file);

    /// <summary>
    /// Moves the new files in. Everything replaced goes to a side folder first and comes back if anything fails. Before the first move it writes down which files
    /// are new, so the next start can put things back even after a power cut. A file of the user's own with the same name is kept as .bak.
    /// </summary>
    static void Place(string from, string to, string version, string stage) {
      var old = Read(to); string side = Path.Combine(stage, "old"); var list = new Listing { version = version }; var mine = new List<string>(); Directory.CreateDirectory(to); int cut = from.TrimEnd('\\').Length + 1; var all = Directory.GetFiles(from, "*", SearchOption.AllDirectories);
      File.WriteAllText(Path.Combine(stage, "added.json"), Store.Json.Serialize(all.Select(f => f.Substring(cut)).Concat(new[] { ListName }).Where(r => !File.Exists(Path.Combine(to, r))).ToList())); Directory.CreateDirectory(side);
      try {
        if (File.Exists(Path.Combine(to, ListName))) Aside(to, ListName, side); foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(to, d.Substring(cut)));
        foreach (var f in all) {
          string rel = f.Substring(cut), dst = Path.Combine(to, rel), was = null; bool setting = settings.Contains(Path.GetExtension(rel).ToLowerInvariant()); list.files[rel] = setting ? Net.Hash(f) : "";
          if (File.Exists(dst)) {
            bool ours = old != null && old.files.TryGetValue(rel, out was); if (setting && Changed(dst, ours ? was : list.files[rel])) continue; /* the user changed it, keep theirs */
            if (!ours && !setting && Net.Hash(dst) != Net.Hash(f)) mine.Add(rel); Aside(to, rel, side);
          }
          File.Move(f, dst);
        }
        if (old != null) foreach (var gone in old.files.Where(k => !list.files.ContainsKey(k.Key))) { var f = Inside(to, gone.Key); if (f != null && File.Exists(f) && !Changed(f, gone.Value)) Aside(to, gone.Key, side); }
        File.WriteAllText(Path.Combine(to, ListName), Store.Json.Serialize(list));
        foreach (var rel in mine) { string b = Path.Combine(to, rel) + ".bak"; for (int n = 2; File.Exists(b); n++) b = Path.Combine(to, rel) + ".bak" + n; File.Move(Path.Combine(side, rel), b); }
        Directory.Move(side, Path.Combine(stage, "done"));
      } catch { Undo(stage, to); throw; }
    }
    static void Aside(string to, string rel, string side) { var b = Path.Combine(side, rel); Directory.CreateDirectory(Path.GetDirectoryName(b)); File.Move(Path.Combine(to, rel), b); }
    /// <summary>Puts everything back to how it was before Place. If some of it is blocked, the side folder stays and the next start tries again.</summary>
    static void Undo(string stage, string to) {
      string side = Path.Combine(stage, "old"); try {
        foreach (var rel in Store.Json.Deserialize<List<string>>(File.ReadAllText(Path.Combine(stage, "added.json"))) ?? new List<string>()) { var f = Inside(to, rel); if (f != null && File.Exists(f)) File.Delete(f); }
        foreach (var f in Directory.GetFiles(side, "*", SearchOption.AllDirectories)) { var dst = Path.Combine(to, f.Substring(side.Length + 1)); Directory.CreateDirectory(Path.GetDirectoryName(dst)); if (File.Exists(dst)) File.Delete(dst); File.Move(f, dst); }
        Directory.Move(side, Path.Combine(stage, "done"));
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException) { }
    }
    static string Inside(string dir, string rel) { try { var f = Path.GetFullPath(Path.Combine(dir, rel)); return f.StartsWith(Path.GetFullPath(dir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? f : null; } catch (Exception e) when (e is ArgumentException || e is NotSupportedException) { return null; } }

    /// <summary>Deletes only what was installed. Saves, settings the user changed, BIOS files and screenshots stay. Says whether anything stayed.</summary>
    public bool Remove(Emulator e) {
      string dir = Dir(e); NotRunning(e, dir); var l = Read(dir) ?? throw new Problem("The list of installed files is gone, so Pulsar can't tell them from your saves. Delete " + dir + " yourself if you don't need anything in it.");
      foreach (var k in l.files) { var f = Inside(dir, k.Key); if (f != null && File.Exists(f) && !Linked(dir, f) && !Changed(f, k.Value)) File.Delete(f); } foreach (var p in e.Portable) { var f = Path.Combine(dir, p); if (File.Exists(f) && new FileInfo(f).Length == 0) File.Delete(f); }
      File.Delete(Path.Combine(dir, ListName)); foreach (var d in Below(dir).OrderByDescending(d => d.Length)) if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
      if (Directory.EnumerateFileSystemEntries(dir).Any()) return true; Directory.Delete(dir); return false;
    }
    /// <summary>People move big folders to another drive and leave a link. What's behind a link isn't ours to delete.</summary>
    static bool Linked(string dir, string file) { for (var d = file; d != null && d.Length > dir.TrimEnd('\\').Length; d = Path.GetDirectoryName(d)) if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) return true; return false; }
    static List<string> Below(string dir) { var r = new List<string>(); foreach (var d in Directory.GetDirectories(dir)) if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) { r.Add(d); r.AddRange(Below(d)); } return r; }
    /// <summary>The version Pulsar installed there, or null.</summary>
    public static string Version(string dir) => Read(dir)?.version;
    static void NotRunning(Emulator e, string dir) { foreach (var x in e.Exes) if (Launcher.Running(new Installed { id = e.Id, exe = Path.Combine(dir, x) })) throw new Problem("Close " + e.Name + " first, then try again."); }
    static void Wipe(string d) { for (int i = 0; i < 5; i++) try { if (Directory.Exists(d)) Directory.Delete(d, true); return; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Thread.Sleep(200); } }
    /// <summary>Cleans up after an install that was cut off, for example by a power cut. If it was already moving files, the old version comes back.</summary>
    public void Sweep() { try { if (Directory.Exists(root)) foreach (var d in Directory.GetDirectories(root, ".new-*")) if (Regex.IsMatch(Path.GetFileName(d), @"\A\.new-[a-z0-9]+-[0-9a-f]{8}\z") is var m && m) { var n = Path.GetFileName(d); if (Directory.Exists(Path.Combine(d, "old"))) Undo(d, Path.Combine(root, n.Substring(5, n.Length - 14))); if (!Directory.Exists(Path.Combine(d, "old"))) Wipe(d); } } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }

    /// <summary>A few first settings for a fresh install, so a controller works from the start. Also answers the questions some emulators ask before the first game. Never changes a file that's there.</summary>
    public static void FirstSettings(string id, string dir) {
      void put(string rel, string text) { var f = Path.Combine(dir, rel); if (File.Exists(f) && new FileInfo(f).Length > 0) return; Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, text.Replace("\r", "").Replace("\n", "\r\n"), new UTF8Encoding(false)); }
      if (id == "retroarch") put("retroarch.cfg", "input_menu_toggle_gamepad_combo = \"4\"\nmenu_show_core_updater = \"true\"\nvideo_fullscreen = \"false\"\nnotification_show_autoconfig = \"true\"\n");
      if (id == "dolphin") { put(@"User\Config\GCPadNew.ini", GcPad); put(@"User\Config\WiimoteNew.ini", Wiimote); put(@"User\Config\Dolphin.ini", "[Analytics]\nEnabled = False\nPermissionAsked = True\n"); }
      if (id == "pcsx2") put(@"inis\PCSX2.ini", Ps2);
      if (id == "rpcs3") { put(@"config\input_configs\global\Default.yml", Ps3); put(@"GuiConfigs\CurrentSettings.ini", "[main_window]\nconfirmationBoxExitGame=false\ninfoBoxEnabledWelcome=false\n"); }
      if (id == "xemu") put("xemu.toml", "[general]\nshow_welcome = false\n");
      if (id == "cemu") { put(@"portable\settings.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<content>\n    <check_update>false</check_update>\n    <use_discord_presence>false</use_discord_presence>\n</content>\n"); put(@"portable\controllerProfiles\controller0.xml", WiiUPad()); }
      if (id == "azahar") put(@"user\config\qt-config.ini", "[UI]\nconfirmClose\\default=false\nconfirmClose=false\n");
      if (id == "vita3k") put(@"portable\config.yml", "initial-setup: true\nshow-welcome: false\ndiscord-rich-presence: false\n");
      // On a new start shadPS4 asks about moving old saves, even when there are none. It doesn't when these folders are there.
      if (id == "shadps4") foreach (var d in new[] { "savedata", "trophy", "inputs" }) Directory.CreateDirectory(Path.Combine(dir, @"user\home\1000", d));
    }
    /// <summary>The right stick points, A and the right trigger are A and B, the left stick and its shoulder buttons are the Nunchuk.</summary>
    const string Wiimote = "[Wiimote1]\nSource = 1\nDevice = XInput/0/Gamepad\nButtons/A = `Button A`\nButtons/B = `Trigger R`\nButtons/1 = `Button X`\nButtons/2 = `Button Y`\nButtons/- = Back\nButtons/+ = Start\nButtons/Home = `Thumb R`\nD-Pad/Up = `Pad N`\nD-Pad/Down = `Pad S`\nD-Pad/Left = `Pad W`\nD-Pad/Right = `Pad E`\nIR/Up = `Right Y+`\nIR/Down = `Right Y-`\nIR/Left = `Right X-`\nIR/Right = `Right X+`\nShake/X = `Shoulder R`\nShake/Y = `Shoulder R`\nShake/Z = `Shoulder R`\nRumble/Motor = `Motor L`|`Motor R`\nExtension = Nunchuk\nNunchuk/Buttons/C = `Shoulder L`\nNunchuk/Buttons/Z = `Trigger L`\nNunchuk/Stick/Up = `Left Y+`\nNunchuk/Stick/Down = `Left Y-`\nNunchuk/Stick/Left = `Left X-`\nNunchuk/Stick/Right = `Left X+`\nNunchuk/Shake/X = `Button B`\nNunchuk/Shake/Y = `Button B`\nNunchuk/Shake/Z = `Button B`\n";
    static readonly string Ps2 = "[UI]\nSettingsVersion = 1\nSetupWizardIncomplete = false\nConfirmShutdown = false\n\n[InputSources]\nKeyboard = true\nMouse = true\nSDL = true\nXInput = true\n\n[Pad1]\nType = DualShock2\n" + string.Join("", "Up:DPadUp Down:DPadDown Left:DPadLeft Right:DPadRight Cross:A Circle:B Square:X Triangle:Y Select:Back Start:Start L1:LeftShoulder R1:RightShoulder L2:+LeftTrigger R2:+RightTrigger L3:LeftStick R3:RightStick LUp:-LeftY LDown:+LeftY LLeft:-LeftX LRight:+LeftX RUp:-RightY RDown:+RightY RLeft:-RightX RRight:+RightX LargeMotor:LargeMotor SmallMotor:SmallMotor".Split(' ').Select(x => x.Split(':')).Select(x => x[0] + " = XInput-0/" + x[1] + "\n"));
    const string Ps3 = "Player 1 Input:\n  Handler: XInput\n  Device: \"XInput Pad #1\"\n  Config:\n    Left Stick Left: LS X-\n    Left Stick Down: LS Y-\n    Left Stick Right: LS X+\n    Left Stick Up: LS Y+\n    Right Stick Left: RS X-\n    Right Stick Down: RS Y-\n    Right Stick Right: RS X+\n    Right Stick Up: RS Y+\n    Start: Start\n    Select: Back\n    PS Button: Guide\n    Square: X\n    Cross: A\n    Circle: B\n    Triangle: Y\n    Left: Left\n    Down: Down\n    Right: Right\n    Up: Up\n    R1: RB\n    R2: RT\n    R3: RS\n    L1: LB\n    L2: LT\n    L3: LS\n    Left Stick Deadzone: 7849\n    Right Stick Deadzone: 8689\n    Left Trigger Threshold: 30\n    Right Trigger Threshold: 30\n";
    /// <summary>Pairs of a button on the GamePad and one on an Xbox controller, by place: the lower button is B.</summary>
    static string WiiUPad() => "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<emulated_controller>\n\t<type>Wii U GamePad</type>\n\t<controller>\n\t\t<api>XInput</api>\n\t\t<uuid>0</uuid>\n\t\t<display_name>Controller 1</display_name>\n\t\t<rumble>0.5</rumble>\n\t\t<axis>\n\t\t\t<deadzone>0.25</deadzone>\n\t\t\t<range>1</range>\n\t\t</axis>\n\t\t<rotation>\n\t\t\t<deadzone>0.25</deadzone>\n\t\t\t<range>1</range>\n\t\t</rotation>\n\t\t<trigger>\n\t\t\t<deadzone>0.25</deadzone>\n\t\t\t<range>1</range>\n\t\t</trigger>\n\t\t<mappings>\n" + string.Join("", "1:13 2:12 3:15 4:14 5:8 6:9 7:42 8:43 9:4 10:5 11:0 12:1 13:2 14:3 15:6 16:7 17:39 18:45 19:44 20:38 21:41 22:47 23:46 24:40".Split(' ').Select(x => x.Split(':')).Select(x => "\t\t\t<entry>\n\t\t\t\t<mapping>" + x[0] + "</mapping>\n\t\t\t\t<button>" + x[1] + "</button>\n\t\t\t</entry>\n")) + "\t\t</mappings>\n\t</controller>\n</emulated_controller>\n";
    const string GcPad = "[GCPad1]\nDevice = XInput/0/Gamepad\nButtons/A = `Button A`\nButtons/B = `Button X`\nButtons/X = `Button B`\nButtons/Y = `Button Y`\nButtons/Z = `Shoulder R`\nButtons/Start = Start\nMain Stick/Up = `Left Y+`\nMain Stick/Down = `Left Y-`\nMain Stick/Left = `Left X-`\nMain Stick/Right = `Left X+`\nC-Stick/Up = `Right Y+`\nC-Stick/Down = `Right Y-`\nC-Stick/Left = `Right X-`\nC-Stick/Right = `Right X+`\nTriggers/L = `Trigger L`\nTriggers/R = `Trigger R`\nTriggers/L-Analog = `Trigger L`\nTriggers/R-Analog = `Trigger R`\nD-Pad/Up = `Pad N`\nD-Pad/Down = `Pad S`\nD-Pad/Left = `Pad W`\nD-Pad/Right = `Pad E`\nRumble/Motor = `Motor L`|`Motor R`\n";

    /// <summary>Fetches one RetroArch core from RetroArch's own server and checks it against the checksum listed there.</summary>
    public static async Task GetCore(Installed retro, string core, IProgress<double> progress, CancellationToken stop) {
      if (Emulators.GetCore(core) == null) throw new Problem("Unknown core."); string name = core + "_libretro.dll", dir = Releases.Retro + "/nightly/windows/x86_64/latest/";
      var m = Regex.Match(await Net.Text(dir + ".index-extended", stop).ConfigureAwait(false), @"^\S+ ([0-9a-fA-F]{8}) " + Regex.Escape(name) + @"\.zip\s*$", RegexOptions.Multiline); if (!m.Success) throw new Problem("RetroArch's server doesn't have this core right now.");
      string file = Folders.CoreFile(retro, core), part = file + ".part"; Directory.CreateDirectory(Path.GetDirectoryName(file)); await Net.Download(dir + name + ".zip", part + ".zip", 0, null, progress, stop).ConfigureAwait(false);
      try {
        using (var z = ZipFile.OpenRead(part + ".zip")) { var e = z.GetEntry(name) ?? throw new Problem("The core wasn't in the download."); e.ExtractToFile(part, true); }
        if (Detect.Crc.Of(part, null) != Convert.ToUInt32(m.Groups[1].Value, 16)) throw new Problem("The core doesn't match its checksum, so it was thrown away. Try again."); if (File.Exists(file)) File.Delete(file); File.Move(part, file);
      } catch (InvalidDataException x) { throw new Problem("The core's download is damaged. Try again.", x); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { throw new Problem("Couldn't save the core: " + x.Message, x); }
      finally { foreach (var f in new[] { part, part + ".zip" }) try { File.Delete(f); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { } }
    }
  }
}
