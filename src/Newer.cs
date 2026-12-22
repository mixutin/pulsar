using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Pulsar {
  /// <summary>A folder that is one game, with the file an emulator opens. Skip means updates and extras, which belong to a game and aren't one.</summary>
  public class Whole {
    public string Dir, File, System; public bool Skip; public Found Found;
    static Whole Not(string dir) => new Whole { Dir = dir, Skip = true };

    /// <summary>Null for an ordinary folder. Only looks for a few names, so a whole disk stays quick.</summary>
    public static Whole Look(string dir) {
      try {
        foreach (var x in new[] { "PS3_GAME", "" }) { string at = x == "" ? dir : Path.Combine(dir, x), sfo = Path.Combine(at, "PARAM.SFO"), boot = Path.Combine(at, @"USRDIR\EBOOT.BIN"); if (!global::System.IO.File.Exists(sfo) || !global::System.IO.File.Exists(boot)) continue; var f = Detect.Sfo(Small(sfo), "ps3"); return f.Kind == "GD" ? Not(dir) : new Whole { Dir = dir, File = boot, System = "ps3", Found = f }; }
        string sce = Path.Combine(dir, @"sce_sys\param.sfo"); if (global::System.IO.File.Exists(sce)) { var f = Detect.Sfo(Small(sce), "vita"); string boot = Path.Combine(dir, "eboot.bin"); bool game = (f.Kind == null || f.Kind.StartsWith("gd")) && global::System.IO.File.Exists(boot) && !Regex.IsMatch(Path.GetFileName(dir), @"-(UPDATE|patch)\z", RegexOptions.IgnoreCase); return game ? new Whole { Dir = dir, File = boot, System = f.System, Found = f } : Not(dir); }
        if (Directory.Exists(Path.Combine(dir, "code")) && Directory.Exists(Path.Combine(dir, "content")) || global::System.IO.File.Exists(Path.Combine(dir, @"meta\meta.xml"))) { var w = WiiU(dir); if (w != null) return w; }
        string tmd = Path.Combine(dir, "title.tmd"); if (global::System.IO.File.Exists(tmd)) { var b = Small(tmd); ulong id = b.Length < 0x194 ? 0 : Newer.Big64(b, 0x18C); uint high = (uint)(id >> 32); if (Newer.WiiUExtra(high)) return Not(dir); if (Newer.WiiUGame(high)) return new Whole { Dir = dir, File = tmd, System = "wiiu", Found = new Found { System = "wiiu", Id = id.ToString("x16"), Locked = true } }; }
        string dol = Path.Combine(dir, @"sys\main.dol"), boot2 = Path.Combine(dir, @"sys\boot.bin"); if (global::System.IO.File.Exists(dol) && global::System.IO.File.Exists(boot2)) { if (Regex.IsMatch(Path.GetFileName(dir), @"\A(UPDATE|CHANNEL)\z") && Directory.Exists(Path.Combine(Path.GetDirectoryName(dir) ?? dir, "DATA"))) return Not(dir); /* parts of the same disc */ var f = Detect.Look(boot2); if (f.System == "wii" || f.System == "gc") return new Whole { Dir = dir, File = dol, System = f.System, Found = f }; }
        string xex = Path.Combine(dir, "default.xex"); if (global::System.IO.File.Exists(xex)) return new Whole { Dir = dir, File = xex, System = "xbox360", Found = Detect.Look(xex) };
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is IndexOutOfRangeException) { }
      return null;
    }
    public static byte[] Small(string file) { using (var f = Newer.Open(file)) return Newer.Bytes(f, 0, 1 << 20); }
    static Whole WiiU(string dir) {
      string code = Path.Combine(dir, "code"), meta = Path.Combine(dir, @"meta\meta.xml"), app = Path.Combine(code, "app.xml"); string m = global::System.IO.File.Exists(meta) ? Encoding.UTF8.GetString(Small(meta)) : "", id = Tag(m, "title_id") ?? (global::System.IO.File.Exists(app) ? Tag(Encoding.UTF8.GetString(Small(app)), "title_id") : null);
      if (id != null && Regex.IsMatch(id, @"\A[0-9A-Fa-f]{16}\z") && Newer.WiiUExtra(Convert.ToUInt32(id.Substring(0, 8), 16))) return Not(dir); if (!Directory.Exists(code)) return null;
      var all = Directory.GetFiles(code, "*.rpx").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(); if (all.Count == 0) return null; string cos = Path.Combine(code, "cos.xml"), main = all[0];
      if (all.Count > 1 && global::System.IO.File.Exists(cos)) { var first = (Tag(Encoding.UTF8.GetString(Small(cos)), "argstr") ?? "").Split(' ')[0]; main = all.FirstOrDefault(f => Path.GetFileName(f).Equals(first, StringComparison.OrdinalIgnoreCase)) ?? main; }
      string name = new[] { "longname_en", "shortname_en", "longname_fr", "longname_de", "longname_es", "longname_it", "longname_ja" }.Select(t => Tag(m, t)).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
      return new Whole { Dir = dir, File = main, System = "wiiu", Found = new Found { System = "wiiu", Id = id?.ToLowerInvariant(), Title = name == null ? null : Regex.Replace(name, @"\s+", " ").Trim(), Serial = Tag(m, "product_code") } };
    }
    /// <summary>Walks through once. A damaged file can't make it slow, which it could with a pattern.</summary>
    public static string Tag(string xml, string name) {
      for (int at = 0; (at = xml.IndexOf("<" + name, at, StringComparison.Ordinal)) >= 0;) { at += name.Length + 1; if (at >= xml.Length) return null; if (xml[at] != '>' && !char.IsWhiteSpace(xml[at])) continue; int from = xml.IndexOf('>', at); if (from < 0) return null; int to = xml.IndexOf('<', ++from); if (to < 0) return null; at = to; if (string.CompareOrdinal(xml, to, "</" + name + ">", 0, name.Length + 3) != 0) continue; var v = xml.Substring(from, to - from).Trim(); return v == "" ? null : global::System.Net.WebUtility.HtmlDecode(v); }
      return null;
    }
  }

  /// <summary>The insides of 3DS, Wii U, Xbox 360 and Vita files. Only headers that lie open are read; nothing here opens anything encrypted.</summary>
  public static class Newer {
    public static bool WiiUGame(uint high) => high == 0x00050000 || high == 0x00050002; public static bool WiiUExtra(uint high) => high == 0x0005000E || high == 0x0005000C;
    public static FileStream Open(string f) => new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    public static byte[] Bytes(Stream f, long at, int n) { if (at < 0 || at >= f.Length || n <= 0) return new byte[0]; f.Position = at; var b = new byte[(int)Math.Min(n, f.Length - at)]; int k = 0, r; while (k < b.Length && (r = f.Read(b, k, b.Length - k)) > 0) k += r; if (k < b.Length) Array.Resize(ref b, k); return b; }
    static bool At(byte[] b, int at, string s) { if (at < 0 || b.Length < at + s.Length) return false; for (int i = 0; i < s.Length; i++) if (b[at + i] != s[i]) return false; return true; }
    static uint Big(byte[] b, int at) => at < 0 || b.Length < at + 4 ? 0 : (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]);
    public static ulong Big64(byte[] b, int at) => (ulong)Big(b, at) << 32 | Big(b, at + 4);
    static uint Low(byte[] b, int at) => at < 0 || b.Length < at + 4 ? 0 : BitConverter.ToUInt32(b, at);
    static string Wide(byte[] b, int at, int n, bool big) { if (at < 0 || b.Length < at + n) return null; string s = (big ? Encoding.BigEndianUnicode : Encoding.Unicode).GetString(b, at, n).Split('\0')[0]; s = Regex.Replace(s, @"[\s\p{C}]+", " ").Trim(); return s == "" ? null : s; }

    // ---- Nintendo 3DS ----
    static readonly HashSet<string> types3 = new HashSet<string> { "3ds", "cci", "cxi", "cia", "3dsx", "zcci", "zcxi", "z3dsx" };
    public static Found N3ds(FileStream f, string ext) {
      if (!types3.Contains(ext)) return null; var r = new Found { System = "3ds" }; var h = Bytes(f, 0, 0x4000); if (At(h, 0, "Z3DS")) return r; var icon = Smdh(f, h, ext, r, out _); if (icon != null) r.Title = Enumerable.Range(0, 12).Select(i => i == 0 ? 1 : i == 1 ? 0 : i).Select(i => Wide(icon, 8 + i * 0x200, 0x80, false)).FirstOrDefault(t => t != null); return r;
    }
    /// <summary>Finds the block with a game's name and icon, and fills in what the headers say on the way.</summary>
    static byte[] Smdh(FileStream f, byte[] h, string ext, Found r, out bool game) {
      game = true; if (At(h, 0, "3DSX")) { if (BitConverter.ToUInt16(h, 4) < 0x2C) return null; return Icon3(Bytes(f, Low(h, 0x20), 0x36C0)); }
      if (At(h, 0x100, "NCSD")) return Ncch(f, (long)Low(h, 0x120) * 0x200, r); if (At(h, 0x100, "NCCH")) return Ncch(f, 0, r);
      if (ext != "cia" || Low(h, 0) != 0x2020) return null; var c = Cia(f); if (c == null) return null; r.Id = c.Title.ToString("x16"); uint high = (uint)(c.Title >> 32); r.Extra = high == 0x0004000E || high == 0x0004008C || high == 0x0004001B; r.Locked = c.Locked;
      var meta = c.Meta > 0 ? Icon3(Bytes(f, c.Meta + 0x400, 0x36C0)) : null; var inside = c.Locked ? null : Ncch(f, c.Content, r); return meta ?? inside;
    }
    static byte[] Icon3(byte[] b) => b.Length == 0x36C0 && At(b, 0, "SMDH") ? b : null;
    static byte[] Ncch(FileStream f, long at, Found r) {
      var h = Bytes(f, at, 0x200); if (h.Length < 0x200 || !At(h, 0x100, "NCCH")) return null; if (r.Id == null) r.Id = BitConverter.ToUInt64(h, 0x118).ToString("x16"); uint high = Low(h, 0x11C); if (high == 0x0004000E || high == 0x0004008C) r.Extra = true;
      string p = Encoding.ASCII.GetString(h, 0x150, 16).Split('\0')[0]; if (Regex.IsMatch(p, @"\A[CK]TR-[A-Z]-[A-Z0-9]{4}\z")) r.Serial = p; if ((h[0x18F] & 4) == 0) { r.Locked = true; return null; }
      long exe = at + (long)Low(h, 0x1A0) * 0x200; var t = Bytes(f, exe, 0x200); for (int i = 0; i < 10 && t.Length == 0x200; i++) if (At(t, i * 16, "icon\0")) return Icon3(Bytes(f, exe + 0x200 + Low(t, i * 16 + 8), 0x36C0)); return null;
    }
    public class Package3 { public ulong Title; public uint First; public bool Locked; public long Content, Meta; }
    /// <summary>A .cia is made for installing. This says what's in it, and so where the emulator puts it.</summary>
    public static Package3 Cia(FileStream f) {
      var h = Bytes(f, 0, 0x20); if (h.Length < 0x20 || Low(h, 0) != 0x2020) return null; long up(long x) => (x + 63) & ~63L; long tmd = up(up(0x2020) + Low(h, 8)); tmd = up(tmd + Low(h, 12)); long content = up(tmd + Low(h, 16)); var t = Bytes(f, tmd, 0xB34); if (t.Length < 0xB34 || Big(t, 0) != 0x00010004) return null; long size = BitConverter.ToInt64(h, 24);
      return new Package3 { Title = Big64(t, 0x18C), First = Big(t, 0xB04), Locked = (t[0xB0B] & 1) != 0, Content = content, Meta = Low(h, 20) >= 0x3AC0 && size > 0 && size < f.Length ? up(content + size) : 0 };
    }
    public static Package3 Cia(string file) { try { using (var f = Open(file)) return Cia(f); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; } }

    // ---- Wii U ----
    public static Found WiiU(FileStream f, byte[] h, string ext) {
      if (ext == "wud" || ext == "wux") { // discs are encrypted, only the number on them can be read
        var d = h; if (At(h, 0, "WUX0")) { long sector = Low(h, 8), size = h.Length < 24 ? 0 : BitConverter.ToInt64(h, 16); if (sector < 256 || sector > 1 << 24 || size <= 0) return new Found { System = "wiiu", Locked = true }; long n = (size + sector - 1) / sector, from = (0x20 + n * 4 + sector - 1) / sector * sector; d = Bytes(f, from, 32); }
        var m = d.Length < 16 ? Match.Empty : Regex.Match(Encoding.ASCII.GetString(d, 0, 16), @"\AWUP-[A-Z]-[A-Z0-9]{4}"); return new Found { System = "wiiu", Locked = true, Serial = m.Success ? m.Value : null };
      }
      return ext == "wua" || ext == "wuhb" || ext == "rpx" ? new Found { System = "wiiu" } : null;
    }

    // ---- Xbox and Xbox 360 ----
    static readonly long[] xboxStarts = { 0, 0x18300000, 0x2080000, 0xFD90000 };
    /// <summary>Both consoles use the same kind of disc. The 360 starts default.xex, the first Xbox default.xbe.</summary>
    public static Found XboxDisc(FileStream f) {
      foreach (long at in xboxStarts) {
        var v = Bytes(f, at + 0x10000, 32); if (v.Length < 32 || !At(v, 0, "MICROSOFT*XBOX*MEDIA")) continue; long xex = Find(f, at, Low(v, 20), Low(v, 24), "default.xex"); if (xex > 0) { var r = Xex(f, at + xex * 2048); return r ?? new Found { System = "xbox360" }; }
        return new Found { System = at == 0x2080000 || at == 0xFD90000 ? "xbox360" : "xbox" };
      }
      return null;
    }
    static long Find(FileStream f, long start, uint sector, uint size, string name) {
      var d = Bytes(f, start + sector * 2048L, (int)Math.Min(size, 1 << 20)); var todo = new Stack<int>(); todo.Push(0); var seen = new HashSet<int>();
      while (todo.Count > 0) { int at = todo.Pop(); if (at + 14 > d.Length || !seen.Add(at)) continue; int left = BitConverter.ToUInt16(d, at), right = BitConverter.ToUInt16(d, at + 2), n = d[at + 13]; if (left == 0xFFFF || at + 14 + n > d.Length) continue; if (string.Equals(Encoding.ASCII.GetString(d, at + 14, n), name, StringComparison.OrdinalIgnoreCase)) return Low(d, at + 4); if (left != 0) todo.Push(left * 4); if (right != 0) todo.Push(right * 4); }
      return 0;
    }
    public static Found Xex(FileStream f, long at) {
      var h = Bytes(f, at, 0x18); if (h.Length < 0x18 || !At(h, 0, "XEX2")) return null; var r = new Found { System = "xbox360" }; int n = (int)Math.Min(256, Big(h, 0x14)); var t = Bytes(f, at + 0x18, n * 8);
      for (int i = 0; i + 8 <= t.Length; i += 8) if (Big(t, i) == 0x00040006) { var x = Bytes(f, at + Big(t, i + 4), 24); if (x.Length == 24) { r.Id = Big(x, 12).ToString("X8"); r.Serial = Number(Big(x, 12)); } }
      return r;
    }
    /// <summary>0x4156081F is AV-2079 on the box.</summary>
    static string Number(uint id) { char a = (char)(id >> 24), b = (char)(id >> 16 & 255); return char.IsLetterOrDigit(a) && char.IsLetterOrDigit(b) && a < 128 && b < 128 ? a + "" + b + "-" + (id & 0xFFFF) : null; }
    /// <summary>What the 360 keeps on its own disk: files without an ending, for games but also for saves, updates and extras.</summary>
    public static bool Xbox(byte[] h) => At(h, 0, "LIVE") || At(h, 0, "PIRS") || At(h, 0, "CON ") || At(h, 0, "XEX2");
    /// <summary>Which disc of a game this package is, counting from 1.</summary>
    public static int DiscOf(string file) { try { using (var f = Open(file)) { var h = Bytes(f, 0x366, 1); return h.Length == 1 ? h[0] : 0; } } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return 0; } }
    public static Found Package(byte[] h) {
      if (!At(h, 0, "LIVE") && !At(h, 0, "PIRS") && !At(h, 0, "CON ") || h.Length < 0x1791) return null; uint kind = Big(h, 0x344); bool game = kind == 0x7000 || kind == 0x4000 || kind == 0xD0000 || kind == 0x80000;
      return new Found { System = "xbox360", Extra = !game, Id = Big(h, 0x360).ToString("X8"), Serial = Number(Big(h, 0x360)), Title = Wide(h, 0x411, 0x100, true) ?? Wide(h, 0x1691, 0x80, true) };
    }

    // ---- PS Vita ----
    static readonly Regex sfoIn = new Regex(@"\A(?:[^/\\]+[/\\])?sce_sys[/\\]param\.sfo\z", RegexOptions.IgnoreCase);
    static ZipArchiveEntry Sfo(ZipArchive z) => z.Entries.Count > 100000 ? null : z.Entries.FirstOrDefault(e => sfoIn.IsMatch(e.FullName) && e.Length < 65536);
    public static Found Vpk(ZipArchive z) {
      var e = Sfo(z); if (e == null) return null; string top = e.FullName.Substring(0, e.FullName.Length - 17); if (!z.Entries.Any(x => x.FullName.Equals(top + "eboot.bin", StringComparison.OrdinalIgnoreCase))) return new Found { System = "vita", Extra = true }; var f = Detect.Sfo(Read(e), "vita"); if (f.System != "vita") return null; f.Extra = f.Kind != null && !f.Kind.StartsWith("gd"); return f;
    }
    static byte[] Read(ZipArchiveEntry e) { using (var s = e.Open()) { var b = new byte[(int)Math.Min(e.Length, 4 << 20)]; int k = 0, r; while (k < b.Length && (r = s.Read(b, k, b.Length - k)) > 0) k += r; return b; } }

    // ---- icons ----
    /// <summary>A console's own little picture of a game. Used until there's a real cover. Copies go into the given folder, the game's files stay as they are.</summary>
    public static string Icon(Game g, string into) {
      try {
        string dir = Path.GetDirectoryName(g.path), own = g.system == "ps3" ? Path.Combine(Path.GetDirectoryName(dir) ?? dir, "ICON0.PNG") : (g.system == "vita" || g.system == "ps4") && Detect.Ext(g.path) == "bin" ? Path.Combine(dir, @"sce_sys\icon0.png") : g.system == "wii" && File.Exists(Path.Combine(dir, "meta.xml")) ? Path.Combine(dir, "icon.png") : null; if (own != null) return File.Exists(own) ? own : null;
        if (g.system != "vita" && g.system != "wiiu" && g.system != "3ds" && g.system != "xbox360" || g.missing) return null; string to = Path.Combine(into, g.id + "-icon.png"); if (File.Exists(to) && File.GetLastWriteTimeUtc(to) >= File.GetLastWriteTimeUtc(g.path)) return to; byte[] png = null; string ext = Detect.Ext(g.path);
        if (g.system == "wiiu") { string t = Path.Combine(Path.GetDirectoryName(dir) ?? dir, @"meta\iconTex.tga"); if (File.Exists(t) && new FileInfo(t).Length < 5 << 20) png = Tga(File.ReadAllBytes(t)); }
        else if (g.system == "vita") using (var z = new ZipArchive(Open(g.path), ZipArchiveMode.Read)) { var s = Sfo(z); var i = s == null ? null : z.Entries.FirstOrDefault(e => e.FullName.Equals(s.FullName.Substring(0, s.FullName.Length - 9) + "icon0.png", StringComparison.OrdinalIgnoreCase)); if (i != null && i.Length < 4 << 20) png = Read(i); }
        else using (var f = Open(g.path)) { if (g.system == "3ds") { var s = Smdh(f, Bytes(f, 0, 0x4000), ext, new Found(), out _); if (s != null) png = Tiles(s); } else { var h = Bytes(f, 0, 0x571A); if (Package(h) != null) { int n = (int)Math.Min(0x4000, Big(h, 0x1712)); if (h.Length >= 0x171A + n && At(h, 0x171B, "PNG")) png = h.Skip(0x171A).Take(n).ToArray(); } } }
        if (png == null) return null; Directory.CreateDirectory(into); File.WriteAllBytes(to, png); return to;
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is ArgumentException || e is NotSupportedException || e is IndexOutOfRangeException || e is OverflowException) { return null; }
    }
    /// <summary>Some games carry a big picture for the console's menu.</summary>
    public static IEnumerable<string> Scenes(Game g) {
      if (g.missing || g.path == null) return new string[0]; string dir = Path.GetDirectoryName(g.path); var l = g.system == "ps3" ? new[] { Path.Combine(Path.GetDirectoryName(dir) ?? dir, "PIC1.PNG") } : g.system == "ps4" ? new[] { Path.Combine(dir, @"sce_sys\pic1.png"), Path.Combine(dir, @"sce_sys\pic0.png") } : g.system == "vita" ? new[] { Path.Combine(dir, @"sce_sys\pic0.png"), Path.Combine(dir, @"sce_sys\livearea\contents\bg.png") } : new string[0]; return l.Where(File.Exists).Take(1).ToList();
    }
    /// <summary>True when the title came from inside the game and not from the name of the file.</summary>
    public static bool NamesItself(Game g) => !g.ownTitle && g.serial != null && (g.system == "wiiu" || g.system == "3ds" || g.system == "ps3" || g.system == "ps4" || g.system == "vita" || g.system == "psp" || g.system == "xbox360" && Detect.Ext(g.path) != "iso" && Detect.Ext(g.path) != "xex");
    /// <summary>What a game file says about itself besides its name. Only a few consoles do that.</summary>
    public static Dictionary<string, string> Inside(Game g) {
      var d = new Dictionary<string, string>(); void put(string k, string v) { if (!string.IsNullOrWhiteSpace(v)) d[k] = Regex.Replace(v, @"\s+", " ").Trim(); } try {
        string dir = Path.GetDirectoryName(g.path);
        if (g.system == "3ds") using (var f = Open(g.path)) { var s = Smdh(f, Bytes(f, 0, 0x4000), Detect.Ext(g.path), new Found(), out _); if (s != null) put("publisher", Wide(s, 0x388, 0x80, false) ?? Wide(s, 0x188, 0x80, false)); }
        else if (g.system == "xbox360" && Detect.Ext(g.path) == "") using (var f = Open(g.path)) { var h = Bytes(f, 0, 0x1791); if (Package(h) != null) put("publisher", Wide(h, 0x1611, 0x80, true)); }
        else if (g.system == "wiiu" && Detect.Ext(g.path) == "rpx") { string m = Path.Combine(Path.GetDirectoryName(dir) ?? dir, @"meta\meta.xml"); if (File.Exists(m)) put("publisher", Whole.Tag(Encoding.UTF8.GetString(Whole.Small(m)), "publisher_en")); }
        else if (g.system == "wii") { string m = Path.Combine(dir, "meta.xml"); if (File.Exists(m)) { string t = Encoding.UTF8.GetString(Whole.Small(m)), day = Whole.Tag(t, "release_date"); put("developer", Whole.Tag(t, "coder")); put("description", Whole.Tag(t, "long_description") ?? Whole.Tag(t, "short_description")); if (day != null && Regex.IsMatch(day, @"\A(19|20)\d{6}")) put("released", day.Substring(0, 4) + "-" + day.Substring(4, 2) + "-" + day.Substring(6, 2)); } }
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is ArgumentException || e is IndexOutOfRangeException || e is OverflowException) { }
      return d.Count == 0 ? null : d;
    }
    public static bool IsIcon(string file) => file != null && Regex.IsMatch(Path.GetFileName(file), @"\A(ICON0|icon|[0-9a-f]+-icon)\.png\z", RegexOptions.IgnoreCase);
    static byte[] Png(int w, int h, byte[] bgra) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4))); var o = new MemoryStream(); e.Save(o); return o.ToArray(); }
    static byte[] Tga(byte[] b) {
      if (b.Length < 18 || b[2] != 2 || b[16] != 32 && b[16] != 24) return null; int w = b[12] | b[13] << 8, h = b[14] | b[15] << 8, n = b[16] / 8, at = 18 + b[0]; if (w < 1 || h < 1 || w > 1024 || h > 1024 || b.Length < at + w * h * n) return null; var o = new byte[w * h * 4]; bool down = (b[17] & 32) != 0;
      for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int s = at + ((down ? y : h - 1 - y) * w + x) * n, d = (y * w + x) * 4; o[d] = b[s]; o[d + 1] = b[s + 1]; o[d + 2] = b[s + 2]; o[d + 3] = n == 4 ? b[s + 3] : (byte)255; }
      return Png(w, h, o);
    }
    /// <summary>The 3DS keeps pictures in blocks of 8 by 8, and each block in a zigzag.</summary>
    static byte[] Tiles(byte[] s) {
      var o = new byte[48 * 48 * 4]; for (int i = 0; i < 48 * 48; i++) { int t = i / 64, p = i % 64, x = t % 6 * 8 + (p & 1 | p >> 1 & 2 | p >> 2 & 4), y = t / 6 * 8 + (p >> 1 & 1 | p >> 2 & 2 | p >> 3 & 4), c = BitConverter.ToUInt16(s, 0x24C0 + i * 2), d = (y * 48 + x) * 4; o[d] = (byte)((c & 31) * 255 / 31); o[d + 1] = (byte)((c >> 5 & 63) * 255 / 63); o[d + 2] = (byte)((c >> 11) * 255 / 31); o[d + 3] = 255; }
      return Png(48, 48, o);
    }
  }
}
