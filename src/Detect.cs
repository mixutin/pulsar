using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Pulsar {
  /// <summary>What a look inside a file says. System is null when it isn't clear.</summary>
  public class Found { public string System, Title, Serial; public uint? Crc;
    /// <summary>The console's own number for the game, and Sony's two letters for what kind of thing it is.</summary>
    public string Id, Kind; /* encrypted, so no emulator can read it as it is */ public bool Locked; /* an update or extra that belongs to a game */ public bool Extra; /* the file inside a zip: its name decides the title */ public string Inner; }

  /// <summary>Reads game files, never writes them. Everything here must survive broken and hostile files.</summary>
  public static class Detect {
    static readonly Encoding Latin = Encoding.GetEncoding(28591);
    static readonly byte[] GbLogo = { 0xCE, 0xED, 0x66, 0x66, 0xCC, 0x0D, 0x00, 0x0B };

    public static string Ext(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

    public static Found Look(string path) => Look(path, false);
    /// <summary>track: another file says that this is a piece of a disc, whatever its name looks like.</summary>
    static Found Look(string path, bool track) {
      try {
        string ext = Ext(path);
        if (ext == "zip" || ext == "vpk") return Zip(path);
        if (ext == "cue" || ext == "gdi" || ext == "m3u" || ext == "ccd") return Sheet(path, 0);
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
          if (ext == "" && !track) { if (f.Length < 24 || !Newer.Xbox(Bytes(f, 0, 4))) return new Found(); } // most files without an ending are something else entirely
          if (ext == "chd") return Chd(f);
          if (ext == "pbp") return Pbp(f);
          var head = Bytes(f, 0, 0x8000 + 16); if (At(head, 0, "XEX2")) return Newer.Xex(f, 0); var newer = ext == "" && !track ? Newer.Package(head) ?? new Found() : Newer.N3ds(f, ext) ?? Newer.WiiU(f, head, ext); if (newer != null) return newer; var cart = Cart(head, ext, f.Length);
          if (cart != null && cart.System == null && ext == "smd") cart.System = "md";
          if (cart != null) return cart;
          return DiscFile(f, head, ext) ?? new Found();
        }
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is ArgumentException || e is NotSupportedException || e is IndexOutOfRangeException || e is OverflowException) { return new Found(); }
    }

    // ---- cartridges ----
    static Found Cart(byte[] h, string ext, long size) {
      if (At(h, 0, "NES\x1A")) return new Found { System = "nes" };
      if (At(h, 0, "FDS\x1A") || At(h, 1, "*NINTENDO-HVC*")) return new Found { System = "fds" };
      if (h.Length > 4 && (U32(h, 0) == 0x80371240 || U32(h, 0) == 0x37804012 || U32(h, 0) == 0x40123780)) return new Found { System = "n64", Serial = N64Serial(h) };
      if (h.Length > 0x150 && GbLogo.Select((b, i) => h[0x104 + i] == b).All(x => x)) return new Found { System = (h[0x143] & 0x80) != 0 && ext != "gb" ? "gbc" : (h[0x143] == 0xC0 ? "gbc" : ext == "gbc" ? "gbc" : "gb") };
      if (h.Length > 0xC0 && h[0xB2] == 0x96 && h[3] == 0xEA && (ext == "gba" || ext == "agb" || ext == "bin")) return new Found { System = "gba", Serial = Code(h, 0xAC, 4) };
      if (ext == "nds" || ext == "dsi") return new Found { System = "nds", Serial = Code(h, 0x0C, 4) };
      if (At(h, 0, "SEGADISC") || At(h, 0, "SEGABOOTDISC")) return null; // a Mega-CD disc says SEGA further on too
      if (At(h, 0x100, "SEGA 32X")) return new Found { System = "s32x", Serial = Sega(h, 0x180) };
      if (At(h, 0x100, "SEGA") || At(h, 0x101, "SEGA")) return new Found { System = ext == "32x" ? "s32x" : "md", Serial = Sega(h, 0x180) };
      if (At(h, 1, "ATARI7800")) return new Found { System = "a7800" };
      if (At(h, 0, "LYNX")) return new Found { System = "lynx" };
      var own = Systems.ByType(ext); if (own != null && !own.Disc) return new Found { System = own.Id };
      return null;
    }
    static string Code(byte[] h, int at, int n) { if (h.Length < at + n) return null; string s = Latin.GetString(h, at, n); return Regex.IsMatch(s, @"\A[A-Z0-9]+\z") ? s : null; }
    static string N64Serial(byte[] h) { if (h.Length < 0x40) return null; var b = (byte[])h.Clone(); Crc.Turn(b, 0x40, b[0]); return Code(b, 0x3B, 4); }
    static string Sega(byte[] h, int at) { if (h.Length < at + 14) return null; var m = Regex.Match(Latin.GetString(h, at, 14), @"[A-Z0-9]{1,4}[- ]?[A-Z0-9]{3,}"); return m.Success ? m.Value.Trim() : null; }
    // ---- discs ----
    static Found DiscFile(FileStream f, byte[] h, string ext) {
      if (h.Length < 0x80) return null;
      if (U32(h, 0x18) == 0x5D1C9EA3) return new Found { System = "wii", Serial = Code(h, 0, 6) };
      if (U32(h, 0x1C) == 0xC2339F3D) return new Found { System = "gc", Serial = Code(h, 0, 6) };
      if (At(h, 0, "WBFS")) { var d = Bytes(f, 1L << Math.Min(16, (int)h[8]), 0x20); return new Found { System = "wii", Serial = d.Length > 6 ? Code(d, 0, 6) : null }; }
      if (At(h, 0, "RVZ\x01") || At(h, 0, "WIA\x01")) return new Found { System = U32(h, 0x48) == 2 ? "wii" : "gc", Serial = h.Length > 0x60 ? Code(h, 0x58, 6) : null };
      if (U32(h, 0) == 0x01C00BB1) return new Found { System = h[4] == 1 ? "wii" : "gc" };
      if (At(h, 0, "CISO")) {
        if (BitConverter.ToUInt32(h, 4) != 0x18 && h.Length > 8) { var d = Bytes(f, 0x8000, 0x20); if (d.Length == 0x20 && (U32(d, 0x1C) == 0xC2339F3D || U32(d, 0x18) == 0x5D1C9EA3)) return new Found { System = U32(d, 0x18) == 0x5D1C9EA3 ? "wii" : "gc", Serial = Code(d, 0, 6) }; }
        return Iso(new CsoDisc(f, h)) ?? new Found { System = "psp" };
      }
      return Newer.XboxDisc(f) ?? Iso(new RawDisc(f));
    }

    /// <summary>A CD, DVD or UMD: first the console's own marks, then the files on it.</summary>
    static Found Iso(IDisc d) {
      var s0 = d.Sector(0); string top = s0 == null ? "" : Latin.GetString(s0, 0, Math.Min(64, s0.Length));
      if (top.StartsWith("SEGA SEGASATURN")) return new Found { System = "saturn", Serial = Trim(s0, 0x20, 10) };
      if (top.StartsWith("SEGA SEGAKATANA")) return new Found { System = "dc", Serial = Trim(s0, 0x40, 10), Title = Trim(s0, 0x80, 128) };
      if (top.StartsWith("SEGADISCSYSTEM") || top.StartsWith("SEGABOOTDISC") || top.StartsWith("SEGADISC")) return new Found { System = "segacd", Serial = Sega(s0, 0x180) };
      var s1 = d.Sector(1); if (s1 != null && Latin.GetString(s1, 0, 128).Contains("PC Engine CD-ROM SYSTEM")) return new Found { System = "pcecd" };
      var v = d.Sector(16); if (v == null || !At(v, 1, "CD001")) return null;
      string id = Trim(v, 8, 32) ?? ""; var fs = new IsoFiles(d, v);
      var sfo = fs.Read("PSP_GAME/PARAM.SFO", 65536); if (sfo != null) return Sfo(sfo, "psp");
      sfo = fs.Read("PS3_GAME/PARAM.SFO", 65536); if (sfo != null || fs.Read("PS3_DISC.SFB", 2048) != null) {
        // Some copies keep the disc's encryption. The names on it can be read, the program can't.
        var r = Sfo(sfo, "ps3"); var boot = fs.Read("PS3_GAME/USRDIR/EBOOT.BIN", 16); r.Locked = boot != null && boot.Length == 16 && !At(boot, 0, "SCE\0") && !At(boot, 0, "\x7F" + "ELF"); return r;
      }
      var cnf = fs.Read("SYSTEM.CNF", 4096);
      if (cnf != null) {
        string t = Latin.GetString(cnf); var m = Regex.Match(t, @"BOOT(2?)\s*=\s*cdrom0?:\\*([^;\r\n]*)", RegexOptions.IgnoreCase);
        if (m.Success) { var n = Regex.Match(Path.GetFileName(m.Groups[2].Value.Replace('\\', '/').Split('/').Last()).ToUpperInvariant(), @"\A([A-Z]{4})[_-]?(\d{3})\.?(\d{2})"); return new Found { System = m.Groups[1].Value == "2" ? "ps2" : "psx", Serial = n.Success ? n.Groups[1].Value + "-" + n.Groups[2].Value + n.Groups[3].Value : null }; }
      }
      if (id.StartsWith("PSP GAME")) return new Found { System = "psp" };
      if (id.StartsWith("PLAYSTATION")) return new Found { System = "psx" };
      return null;
    }
    static string Trim(byte[] b, int at, int n) { if (b == null || b.Length < at + n) return null; string s = Latin.GetString(b, at, n).Split('\0')[0].Trim(); return s == "" ? null : s; }

    interface IDisc { byte[] Sector(long n); }
    /// <summary>Plain images, with 2048 bytes a sector or the raw 2352 of a CD.</summary>
    class RawDisc : IDisc {
      readonly Stream f; readonly int size = 2048, skip;
      public RawDisc(Stream f) {
        this.f = f; var h = Bytes(f, 0, 16);
        if (h.Length == 16 && h[0] == 0 && h[11] == 0 && Enumerable.Range(1, 10).All(i => h[i] == 0xFF)) { size = 2352; skip = h[15] == 2 ? 24 : 16; }
      }
      public byte[] Sector(long n) { if (n < 0 || n > 1L << 32) return null; var b = Bytes(f, n * size + skip, 2048); return b.Length == 2048 ? b : null; }
    }
    /// <summary>Compressed PSP images. Only the few sectors asked for are unpacked.</summary>
    class CsoDisc : IDisc {
      readonly Stream f; readonly int block, shift; readonly long total;
      public CsoDisc(Stream f, byte[] h) { this.f = f; total = BitConverter.ToInt64(h, 8); block = BitConverter.ToInt32(h, 16); shift = h[21]; if (block < 2048 || block > 1 << 20 || block % 2048 != 0 || shift > 16) throw new InvalidDataException(); }
      public byte[] Sector(long n) {
        if (n < 0 || n * 2048 >= total) return null; long b = n * 2048 / block; var x = Bytes(f, 24 + b * 4, 8); if (x.Length < 8) return null;
        uint a = BitConverter.ToUInt32(x, 0), z = BitConverter.ToUInt32(x, 4); long from = (long)(a & 0x7FFFFFFF) << shift, to = (long)(z & 0x7FFFFFFF) << shift; if (to < from || to - from > block * 2L) return null;
        var raw = Bytes(f, from, (int)(to - from)); int at = (int)(n * 2048 % block);
        if ((a & 0x80000000) == 0) using (var s = new DeflateStream(new MemoryStream(raw), CompressionMode.Decompress)) { var o = new byte[block]; int k = 0, r; while (k < block && (r = s.Read(o, k, block - k)) > 0) k += r; raw = o; }
        if (raw.Length < at + 2048) return null; var part = new byte[2048]; Array.Copy(raw, at, part, 0, 2048); return part;
      }
    }
    /// <summary>Just enough of ISO 9660 to open a file by name.</summary>
    class IsoFiles {
      readonly IDisc d; readonly uint root, rootSize;
      public IsoFiles(IDisc d, byte[] v) { this.d = d; root = BitConverter.ToUInt32(v, 158); rootSize = BitConverter.ToUInt32(v, 166); }
      public byte[] Read(string path, int max) {
        uint at = root, size = rootSize; var parts = path.Split('/');
        for (int p = 0; p < parts.Length; p++) {
          bool hit = false;
          for (uint s = 0; s < Math.Min(64, (size + 2047) / 2048) && !hit; s++) {
            var b = d.Sector((long)at + s); if (b == null) return null;
            for (int i = 0; i < 2048 - 33 && b[i] > 33 && i + b[i] <= 2048; i += b[i]) {
              int n = b[i + 32]; if (33 + n > b[i]) break; string name = Latin.GetString(b, i + 33, n).Split(';')[0].TrimEnd('.');
              if (string.Equals(name, parts[p], StringComparison.OrdinalIgnoreCase)) { at = BitConverter.ToUInt32(b, i + 2); size = BitConverter.ToUInt32(b, i + 10); hit = true; break; }
            }
          }
          if (!hit) return null;
        }
        var o = new MemoryStream(); for (uint s = 0; o.Length < Math.Min(size, (uint)max); s++) { var b = d.Sector((long)at + s); if (b == null) return null; o.Write(b, 0, (int)Math.Min(2048, Math.Min(size, (uint)max) - o.Length)); }
        return o.ToArray();
      }
    }

    /// <summary>Sony's little table with a game's title and number.</summary>
    public static Found Sfo(byte[] b, string system) {
      var r = new Found { System = system }; if (b == null || b.Length < 20 || U32(b, 0) != 0x00505346) return r;
      int keys = BitConverter.ToInt32(b, 8), data = BitConverter.ToInt32(b, 12), n = Math.Min(256, BitConverter.ToInt32(b, 16));
      for (int i = 0; i < n && 36 + i * 16 <= b.Length; i++) {
        int e = 20 + i * 16, k = keys + BitConverter.ToUInt16(b, e), len = BitConverter.ToInt32(b, e + 4), at = data + BitConverter.ToInt32(b, e + 12); if (k < 0 || k >= b.Length || at < 0 || len < 0 || at > b.Length - len) continue;
        int z = Array.IndexOf(b, (byte)0, k); string key = Latin.GetString(b, k, (z < 0 ? b.Length : z) - k); if (key.StartsWith("PSP2_")) r.System = "vita"; else if (r.System == "vita" && (key == "SYSTEM_VER" || key == "APP_TYPE")) r.System = "ps4";
        if (key == "TITLE") r.Title = Regex.Replace(Encoding.UTF8.GetString(b, at, len).Split('\0')[0], @"\s+", " ").Trim();
        if (key == "DISC_ID" || key == "TITLE_ID") { string s = Latin.GetString(b, at, len).Split('\0')[0]; r.Id = Regex.IsMatch(s, @"\A[A-Z0-9]{9}\z") ? s : null; r.Serial = Regex.IsMatch(s, @"\A[A-Z]{4}\d{5}\z") ? s.Substring(0, 4) + "-" + s.Substring(4) : null; }
        if (key == "CATEGORY") r.Kind = Latin.GetString(b, at, len).Split('\0')[0]; if (key == "CATEGORY" && Latin.GetString(b, at, len).StartsWith("ME")) r.System = "psx";
      }
      if (r.Title == "") r.Title = null; return r;
    }
    static Found Pbp(Stream f) {
      var h = Bytes(f, 0, 40); if (h.Length < 40 || !At(h, 0, "\0PBP")) return new Found();
      uint a = BitConverter.ToUInt32(h, 8), z = BitConverter.ToUInt32(h, 12); return z <= a || z - a > 65536 ? new Found { System = "psp" } : Sfo(Bytes(f, a, (int)(z - a)), "psp");
    }
    /// <summary>MAME's compressed discs. Only the notes at the front are readable without unpacking: GD-ROM is Dreamcast, the rest needs the folder's name.</summary>
    static Found Chd(Stream f) {
      var h = Bytes(f, 0, 124); if (h.Length < 124 || !At(h, 0, "MComprHD") || U32(h, 12) != 5) return new Found();
      long at = (long)U64(h, 48); for (int i = 0; i < 200 && at > 0 && at < f.Length; i++) { var m = Bytes(f, at, 16); if (m.Length < 16) break; if (At(m, 0, "CHGD") || At(m, 0, "CHGT")) return new Found { System = "dc" }; at = (long)U64(m, 8); }
      return new Found();
    }

    // ---- files that point at other files ----
    static readonly Regex Quoted = new Regex(@"^\s*FILE\s+(?:""([^""]+)""|(\S+))", RegexOptions.IgnoreCase | RegexOptions.Multiline), GdiLine = new Regex(@"^\s*\d+\s+\d+\s+\d+\s+\d+\s+(?:""([^""]+)""|(\S+))", RegexOptions.Multiline);
    /// <summary>The files a .cue, .gdi, .m3u or .ccd belongs together with, as full paths inside the same folder tree.</summary>
    public static List<string> Parts(string path) {
      var r = new List<string>(); try {
        string ext = Ext(path), dir = Path.GetDirectoryName(path); if (new FileInfo(path).Length > 1 << 20) return r; string t = File.ReadAllText(path); IEnumerable<string> names;
        if (ext == "cue") names = Quoted.Matches(t).Cast<Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        else if (ext == "gdi") names = GdiLine.Matches(t).Cast<Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        else if (ext == "m3u") names = t.Split('\n').Select(l => l.Trim().Split('|')[0]).Where(l => l != "" && !l.StartsWith("#"));
        else names = new[] { "img", "sub", "bin" }.Select(x => Path.GetFileNameWithoutExtension(path) + "." + x);
        string home = Path.GetPathRoot(Path.GetFullPath(path)); foreach (var n in names) { if (n.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue; var full = Path.GetFullPath(Path.Combine(dir, n)); if (full.StartsWith(@"\\") && !string.Equals(Path.GetPathRoot(full), home, StringComparison.OrdinalIgnoreCase)) continue; /* a file must not send Windows to somebody else's server */ if (File.Exists(full)) r.Add(full); }
      } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException) { }
      return r;
    }
    static Found Sheet(string path, int depth) {
      string ext = Ext(path); var parts = Parts(path); if (ext == "gdi") { var g = parts.Skip(2).Select(p => LookPart(p, depth)).FirstOrDefault(x => x.System == "dc"); return g ?? new Found { System = "dc" }; }
      foreach (var p in parts.Take(4)) { var r = LookPart(p, depth); if (r.System != null) return r; }
      return new Found();
    }
    static Found LookPart(string p, int depth) { string e = Ext(p); if (e == "cue" || e == "gdi" || e == "ccd") return depth > 1 ? new Found() : Sheet(p, depth + 1); if (e == "m3u" || e == "zip") return new Found(); return Look(p, true); }

    // ---- zips ----
    static Found Zip(string path) {
      using (var z = new ZipArchive(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), ZipArchiveMode.Read, false)) {
        var app = Newer.Vpk(z); if (app != null) return app; if (z.Entries.Count > 2000) return new Found();
        var games = z.Entries.Where(e => { var s = Systems.ByType(Ext(Safe(e.Name))); return s != null && !s.Disc; }).ToList();
        if (games.Count == 0) { // a .bin can still be a Mega Drive or Atari game
          var bins = z.Entries.Where(e => Ext(Safe(e.Name)) == "bin" && e.Length < 16 << 20).ToList(); if (bins.Count != 1) return new Found(); var b = Read(bins[0], 0x8010); var c = Cart(b, "bin", bins[0].Length); return new Found { System = c?.System, Serial = c?.Serial, Inner = bins[0].Name, Crc = b.Length > 16 ? Crc.Of(bins[0], c?.System) : (uint?)null };
        }
        if (games.Select(e => Systems.ByType(Ext(Safe(e.Name))).Id).Distinct().Count() > 1) return new Found();
        var g = games.OrderByDescending(e => e.Length).First(); if (g.Length > 1L << 30) return new Found { System = Systems.ByType(Ext(Safe(g.Name))).Id, Inner = g.Name };
        var r = Cart(Read(g, 0x8010), Ext(Safe(g.Name)), g.Length) ?? new Found { System = Systems.ByType(Ext(Safe(g.Name))).Id }; r.Inner = g.Name; r.Crc = Crc.Of(g, r.System); return r;
      }
    }
    static string Safe(string n) => n.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ? "" : n;
    static byte[] Read(ZipArchiveEntry e, int n) { using (var s = e.Open()) { var b = new byte[(int)Math.Min(n, Math.Max(0, e.Length))]; int k = 0, r; while (k < b.Length && (r = s.Read(b, k, b.Length - k)) > 0) k += r; Array.Resize(ref b, k); return b; } }

    static byte[] Bytes(Stream f, long at, int n) { if (at < 0 || at >= f.Length || n <= 0) return new byte[0]; f.Position = at; var b = new byte[(int)Math.Min(n, f.Length - at)]; int k = 0, r; while (k < b.Length && (r = f.Read(b, k, b.Length - k)) > 0) k += r; if (k < b.Length) Array.Resize(ref b, k); return b; }
    static bool At(byte[] b, int at, string s) { if (b.Length < at + s.Length) return false; for (int i = 0; i < s.Length; i++) if (b[at + i] != s[i]) return false; return true; }
    static uint U32(byte[] b, int at) => b.Length < at + 4 ? 0 : (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]);
    static ulong U64(byte[] b, int at) => (ulong)U32(b, at) << 32 | U32(b, at + 4);

    /// <summary>The checksum the public title lists use: of the game itself, without the extra header some dumps have.</summary>
    public static class Crc {
      static readonly uint[][] T = Make();
      static uint[][] Make() { var t = Enumerable.Range(0, 8).Select(_ => new uint[256]).ToArray(); for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; t[0][i] = c; } for (int j = 1; j < 8; j++) for (int i = 0; i < 256; i++) t[j][i] = (t[j - 1][i] >> 8) ^ t[0][t[j - 1][i] & 255]; return t; }
      public static uint Add(uint c, byte[] b, int at, int n) {
        int end = at + n; while (n >= 8) { uint a = c ^ BitConverter.ToUInt32(b, at), z = BitConverter.ToUInt32(b, at + 4); c = T[7][a & 255] ^ T[6][a >> 8 & 255] ^ T[5][a >> 16 & 255] ^ T[4][a >> 24] ^ T[3][z & 255] ^ T[2][z >> 8 & 255] ^ T[1][z >> 16 & 255] ^ T[0][z >> 24]; at += 8; n -= 8; }
        for (; at < end; at++) c = T[0][(c ^ b[at]) & 255] ^ (c >> 8); return c;
      }
      static uint Of(Stream s, long length, string system) {
        var b = new byte[1 << 16]; uint c = 0xFFFFFFFF; int have = 0, r; while (have < 1024 && (r = s.Read(b, have, 1024 - have)) > 0) have += r;
        int skip = system == "nes" && At(b, 0, "NES\x1A") || system == "fds" && At(b, 0, "FDS\x1A") ? 16 : system == "lynx" && At(b, 0, "LYNX") ? 64 : system == "a7800" && At(b, 1, "ATARI7800") ? 128 : (system == "snes" || system == "pce") && length % 1024 == 512 ? 512 : 0;
        int order = system == "n64" && b[0] != 0x80 ? b[0] : 0; Turn(b, have, order); c = Add(c, b, skip, Math.Max(0, have - skip));
        while (true) { int k = 0; while (k < b.Length && (r = s.Read(b, k, b.Length - k)) > 0) k += r; if (k == 0) break; Turn(b, k, order); c = Add(c, b, 0, k); }
        return ~c;
      }
      /// <summary>Turns the other two byte orders of N64 files into the usual one.</summary>
      public static void Turn(byte[] b, int n, int order) { n &= ~3; if (order == 0x37) for (int i = 0; i < n; i += 2) { var t = b[i]; b[i] = b[i + 1]; b[i + 1] = t; } else if (order == 0x40) for (int i = 0; i < n; i += 4) Array.Reverse(b, i, 4); }
      public static uint? Of(string path, string system) {
        try { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan)) return Of(f, f.Length, system); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
      }
      public static uint? Of(ZipArchiveEntry e, string system) { using (var s = e.Open()) return Of(s, e.Length, system); }
    }
  }
}
