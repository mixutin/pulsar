using System;
using System.Collections.Generic;
using System.Linq;

namespace Pulsar {
  /// <summary>Something the user can be told in plain words.</summary>
  public class Problem : Exception { public Problem(string message, Exception inner = null) : base(message, inner) { } }

  /// <summary>A console, and everything the app knows about its files.</summary>
  public class GameSystem {
    public string Id, Name, Short, Color;
    /// <summary>File types that only this console uses.</summary>
    public string[] Own = new string[0];
    /// <summary>File types it shares with others. These need a look inside the file, or a folder with the console's name.</summary>
    public string[] Shared = new string[0];
    /// <summary>Folder names people use, in small letters without spaces and signs.</summary>
    public string[] Folders = new string[0];
    /// <summary>The list in libretro-database, which is also the folder name for pictures in RetroArch.</summary>
    public string List, ListGroup = "no-intro"; /* an empty group: there is no list with names that helps */
    public int Igdb; public bool Disc;
    /// <summary>What can play it, best first: "dolphin", or "retroarch:snes9x" for a RetroArch core.</summary>
    public string[] Engines;
  }

  public static class Systems {
    static string[] W(string s) => s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
    static GameSystem S(string id, string name, string shrt, string color, string own, string shared, string folders, string list, int igdb, string engines, bool disc = false, string group = null) =>
      new GameSystem { Id = id, Name = name, Short = shrt, Color = color, Own = W(own), Shared = W(shared), Folders = W(folders).Concat(new[] { id, Key(name) }).Distinct().ToArray(), List = list, ListGroup = group ?? (disc ? "redump" : "no-intro"), Igdb = igdb, Engines = W(engines), Disc = disc };

    public static readonly GameSystem[] All = {
      S("nes", "NES", "NES", "#FF6B5E", "nes unf unif", "", "famicom nintendoentertainmentsystem nintendonintendoentertainmentsystem fc", "Nintendo - Nintendo Entertainment System", 18, "retroarch:mesen retroarch:nestopia"),
      S("fds", "Famicom Disk System", "FDS", "#FF8A5E", "fds", "", "nintendofamilycomputerdisksystem familycomputerdisksystem", "Nintendo - Family Computer Disk System", 51, "retroarch:mesen retroarch:nestopia"),
      S("snes", "Super Nintendo", "SNES", "#A996FF", "sfc smc swc fig", "", "superfamicom sfc supernintendoentertainmentsystem nintendosupernintendoentertainmentsystem", "Nintendo - Super Nintendo Entertainment System", 19, "retroarch:snes9x retroarch:bsnes"),
      S("n64", "Nintendo 64", "N64", "#58C96B", "n64 z64 v64", "", "nintendonintendo64", "Nintendo - Nintendo 64", 4, "retroarch:mupen64plus_next retroarch:parallel_n64"),
      S("gc", "GameCube", "GC", "#8F8BFF", "gcm gcz", "iso rvz wia ciso dol", "nintendogamecube ngc gcn", "Nintendo - GameCube", 21, "dolphin", true),
      S("wii", "Wii", "WII", "#7FD4F2", "wbfs", "iso rvz wia ciso wad dol", "nintendowii", "Nintendo - Wii", 5, "dolphin", true),
      S("wiiu", "Wii U", "WII U", "#34C3E0", "wud wux wua wuhb rpx", "", "nintendowiiu", "Nintendo - Wii U", 41, "cemu", true, ""),
      S("gb", "Game Boy", "GB", "#B7CF4F", "gb dmg", "", "nintendogameboy", "Nintendo - Game Boy", 33, "mgba retroarch:gambatte retroarch:mgba"),
      S("gbc", "Game Boy Color", "GBC", "#E8C34A", "gbc", "", "nintendogameboycolor gameboycolour", "Nintendo - Game Boy Color", 22, "mgba retroarch:gambatte retroarch:mgba"),
      S("gba", "Game Boy Advance", "GBA", "#7C8CFF", "gba agb", "", "nintendogameboyadvance", "Nintendo - Game Boy Advance", 24, "mgba retroarch:mgba"),
      S("nds", "Nintendo DS", "DS", "#9FB4C7", "nds dsi", "", "ds nintendods nintendonintendods", "Nintendo - Nintendo DS", 20, "melonds retroarch:melondsds"),
      S("3ds", "Nintendo 3DS", "3DS", "#E8607C", "3ds cci cxi cia 3dsx zcci zcxi z3dsx", "", "n3ds new3ds nintendonintendo3ds nintendonew3ds", "Nintendo - Nintendo 3DS", 37, "azahar", true, "no-intro"),
      S("vb", "Virtual Boy", "VB", "#FF4A4A", "vb vboy", "", "nintendovirtualboy", "Nintendo - Virtual Boy", 87, "retroarch:mednafen_vb"),
      S("sg1000", "SG-1000", "SG", "#6FB7E8", "sg", "", "segasg1000", "Sega - SG-1000", 84, "retroarch:genesis_plus_gx"),
      S("sms", "Master System", "SMS", "#E8574A", "sms", "", "segamastersystem segamastersystemmarkiii mark3", "Sega - Master System - Mark III", 64, "retroarch:genesis_plus_gx retroarch:picodrive"),
      S("md", "Mega Drive", "MD", "#5E8BFF", "md gen smd 68k", "bin", "genesis megadrive segamegadrive segagenesis segamegadrivegenesis", "Sega - Mega Drive - Genesis", 29, "retroarch:genesis_plus_gx retroarch:picodrive"),
      S("s32x", "Mega Drive 32X", "32X", "#FF9D45", "32x", "bin", "32x sega32x", "Sega - 32X", 30, "retroarch:picodrive"),
      S("gg", "Game Gear", "GG", "#58D0C0", "gg", "", "segagamegear", "Sega - Game Gear", 35, "retroarch:genesis_plus_gx"),
      S("segacd", "Mega-CD", "MCD", "#5FA2D9", "", "cue iso chd bin m3u ccd", "segacd megacd segamegacd segamegacdsegacd scd", "Sega - Mega-CD - Sega CD", 78, "retroarch:genesis_plus_gx retroarch:picodrive", true),
      S("saturn", "Saturn", "SAT", "#8FA3D9", "", "cue iso chd bin m3u ccd", "segasaturn ss", "Sega - Saturn", 32, "retroarch:mednafen_saturn", true),
      S("dc", "Dreamcast", "DC", "#FF9B52", "gdi cdi", "cue chd bin m3u", "segadreamcast", "Sega - Dreamcast", 23, "flycast retroarch:flycast", true),
      S("psx", "PlayStation", "PS1", "#B9C3D6", "", "cue bin iso img chd pbp m3u ccd", "ps1 psone playstation1 sonyplaystation", "Sony - PlayStation", 7, "duckstation retroarch:pcsx_rearmed retroarch:swanstation", true),
      S("ps2", "PlayStation 2", "PS2", "#5D7DFF", "", "iso bin cue chd cso img mdf gz", "sonyplaystation2", "Sony - PlayStation 2", 8, "pcsx2", true),
      S("ps3", "PlayStation 3", "PS3", "#C9CFDB", "", "iso", "sonyplaystation3", "Sony - PlayStation 3", 9, "rpcs3", true),
      S("ps4", "PlayStation 4", "PS4", "#4F8BE8", "", "", "sonyplaystation4", "Sony - PlayStation 4", 48, "shadps4", true, ""),
      S("psp", "PSP", "PSP", "#86A9C9", "cso", "iso pbp chd", "sonypsp playstationportable sonyplaystationportable", "Sony - PlayStation Portable", 38, "ppsspp", true),
      S("vita", "PS Vita", "VITA", "#6CA6FF", "vpk", "", "psvita playstationvita sonyplaystationvita sonypsvita", "Sony - PlayStation Vita", 46, "vita3k", true, ""),
      S("xbox", "Xbox", "XBOX", "#6FD43F", "xiso", "iso", "microsoftxbox ogxbox originalxbox", "Microsoft - Xbox", 11, "xemu", true),
      S("xbox360", "Xbox 360", "X360", "#A4D65E", "xex", "iso", "x360 360 microsoftxbox360", "Microsoft - Xbox 360", 12, "xenia", true),
      S("a2600", "Atari 2600", "2600", "#D98A4B", "a26", "bin", "atari vcs", "Atari - 2600", 59, "retroarch:stella"),
      S("a7800", "Atari 7800", "7800", "#D9B24B", "a78", "bin", "", "Atari - 7800", 60, "retroarch:prosystem"),
      S("lynx", "Atari Lynx", "LYNX", "#F0B95A", "lnx lyx", "", "lynx", "Atari - Lynx", 61, "retroarch:handy"),
      S("pce", "PC Engine", "PCE", "#FF7FA5", "pce", "", "turbografx16 turbografx tg16 necpcengineturbografx16 pcengineturbografx16", "NEC - PC Engine - TurboGrafx 16", 86, "retroarch:mednafen_pce_fast"),
      S("pcecd", "PC Engine CD", "PCD", "#FF9FC0", "", "cue chd m3u ccd", "turbografxcd tgcd necpcenginecdturbografxcd", "NEC - PC Engine CD - TurboGrafx-CD", 150, "retroarch:mednafen_pce_fast", true),
      S("ngp", "Neo Geo Pocket", "NGP", "#5CC2D6", "ngp ngc ngpc", "", "neogeopocketcolor snkneogeopocket snkneogeopocketcolor ngpc", "SNK - Neo Geo Pocket Color", 120, "retroarch:mednafen_ngp"),
      S("ws", "WonderSwan", "WS", "#C6E05C", "ws wsc pc2", "", "wonderswancolor bandaiwonderswan bandaiwonderswancolor wsc", "Bandai - WonderSwan Color", 57, "retroarch:mednafen_wswan"),
    };
    static readonly Dictionary<string, GameSystem> byId = All.ToDictionary(x => x.Id);
    static readonly Dictionary<string, GameSystem> byOwn = All.SelectMany(s => s.Own.Select(e => new { e, s })).ToDictionary(x => x.e, x => x.s);
    static readonly Dictionary<string, GameSystem> byFolder = All.SelectMany(s => s.Folders.Select(f => new { f, s })).GroupBy(x => x.f).ToDictionary(g => g.Key, g => g.First().s);
    public static readonly HashSet<string> SharedTypes = new HashSet<string>(All.SelectMany(s => s.Shared));

    public static GameSystem Get(string id) => id != null && byId.TryGetValue(id, out var s) ? s : null;
    public static GameSystem ByType(string ext) => byOwn.TryGetValue(ext, out var s) ? s : null;
    public static string Key(string name) => new string(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    /// <summary>The console a folder is named after, looking from the file's own folder up to the library folder.</summary>
    public static GameSystem ByFolder(string file, string root) {
      string top = root.TrimEnd('\\'); var dir = System.IO.Path.GetDirectoryName(file);
      while (!string.IsNullOrEmpty(dir)) {
        if (byFolder.TryGetValue(Key(System.IO.Path.GetFileName(dir) ?? ""), out var s)) return s;
        if (dir.TrimEnd('\\').Length <= top.Length) break; dir = System.IO.Path.GetDirectoryName(dir);
      }
      return null;
    }
  }

  /// <summary>A RetroArch core the app can fetch from RetroArch's own server.</summary>
  public class Core { public string Id, Name, Licence; }

  /// <summary>An emulator, where it officially comes from, and how to start a game in it.</summary>
  public class Emulator {
    public string Id, Name, Plays, Licence, Home, Code, Note = "";
    public string[] Exes;
    /// <summary>"github:owner/repo", "dolphin", "retroarch", or "" when the app only links to the official page.</summary>
    public string Source = "";
    /// <summary>Picks the Windows file out of a GitHub release.</summary>
    public string Asset;
    /// <summary>Empty files, or folders when they end with a backslash, that keep settings and saves inside the emulator's own folder.</summary>
    public string[] Portable = new string[0];
    /// <summary>Whether the makers publish a SHA-256 to check the download against.</summary>
    public bool Hashed;
    /// <summary>Releases are named after code changes, so the day they came out is the version.</summary>
    public bool Dated;
    /// <summary>Needs Microsoft's Visual C++ runtime, which not every PC has.</summary>
    public bool Runtime;
    /// <summary>Still young: many games don't run yet.</summary>
    public bool Early;
    public bool CanInstall => Source != "";
  }

  public static class Emulators {
    public static readonly Emulator[] All = {
      new Emulator { Id = "retroarch", Name = "RetroArch", Plays = "NES, SNES, N64, Mega Drive, Saturn, PlayStation and many more", Licence = "GPL-3.0", Home = "https://www.retroarch.com/", Code = "https://github.com/libretro/RetroArch", Exes = new[] { "retroarch.exe" }, Source = "retroarch" },
      new Emulator { Id = "dolphin", Name = "Dolphin", Plays = "GameCube and Wii", Licence = "GPL-2.0-or-later", Home = "https://dolphin-emu.org/", Code = "https://github.com/dolphin-emu/dolphin", Exes = new[] { "Dolphin.exe" }, Source = "dolphin", Portable = new[] { "portable.txt" } },
      new Emulator { Id = "pcsx2", Name = "PCSX2", Plays = "PlayStation 2", Licence = "GPL-3.0", Home = "https://pcsx2.net/", Code = "https://github.com/PCSX2/pcsx2", Exes = new[] { "pcsx2-qt.exe", "pcsx2-qtx64-avx2.exe", "pcsx2-qtx64.exe" }, Source = "github:PCSX2/pcsx2", Asset = @"windows-x64-Qt\.7z$", Portable = new[] { "portable.txt" }, Hashed = true },
      new Emulator { Id = "duckstation", Name = "DuckStation", Plays = "PlayStation", Licence = "CC-BY-NC-ND-4.0", Home = "https://github.com/stenzek/duckstation", Code = "https://github.com/stenzek/duckstation", Exes = new[] { "duckstation-qt-x64-ReleaseLTCG.exe", "duckstation-qt-x64-ReleaseLTCG-SSE2.exe", "duckstation-qt.exe" }, Note = "Its maker doesn't want other programs to package it, so get it from the official page. Pulsar finds it by itself afterwards." },
      new Emulator { Id = "ppsspp", Name = "PPSSPP", Plays = "PSP", Licence = "GPL-2.0-or-later", Home = "https://www.ppsspp.org/", Code = "https://github.com/hrydgard/ppsspp", Exes = new[] { "PPSSPPWindows64.exe", "PPSSPPWindows.exe" }, Source = "github:hrydgard/ppsspp", Asset = @"Windows-x64\.zip$", Hashed = true },
      new Emulator { Id = "melonds", Name = "melonDS", Plays = "Nintendo DS", Licence = "GPL-3.0", Home = "https://melonds.kuribo64.net/", Code = "https://github.com/melonDS-emu/melonDS", Exes = new[] { "melonDS.exe" }, Source = "github:melonDS-emu/melonDS", Asset = @"windows-x86_64\.zip$", Portable = new[] { "portable.txt" }, Hashed = true },
      new Emulator { Id = "mgba", Name = "mGBA", Plays = "Game Boy, Color and Advance", Licence = "MPL-2.0", Home = "https://mgba.io/", Code = "https://github.com/mgba-emu/mgba", Exes = new[] { "mGBA.exe" }, Source = "github:mgba-emu/mgba", Asset = @"win64\.7z$", Portable = new[] { "portable.ini" } },
      new Emulator { Id = "flycast", Name = "Flycast", Plays = "Dreamcast", Licence = "GPL-2.0", Home = "https://www.flyca.st/", Code = "https://github.com/flyinghead/flycast", Exes = new[] { "flycast.exe" }, Source = "github:flyinghead/flycast", Asset = @"flycast-win64-[\d.]+\.zip$", Hashed = true },
      new Emulator { Id = "rpcs3", Name = "RPCS3", Plays = "PlayStation 3", Licence = "GPL-2.0", Home = "https://rpcs3.net/", Code = "https://github.com/RPCS3/rpcs3", Exes = new[] { "rpcs3.exe" }, Source = "github:RPCS3/rpcs3-binaries-win", Asset = @"win64_msvc\.7z$", Hashed = true, Runtime = true },
      new Emulator { Id = "xemu", Name = "xemu", Plays = "Xbox", Licence = "GPL-2.0", Home = "https://xemu.app/", Code = "https://github.com/xemu-project/xemu", Exes = new[] { "xemu.exe" }, Source = "github:xemu-project/xemu", Asset = @"^xemu-[\d.]+-windows-x86_64\.zip$", Hashed = true },
      new Emulator { Id = "cemu", Name = "Cemu", Plays = "Wii U", Licence = "MPL-2.0", Home = "https://cemu.info/", Code = "https://github.com/cemu-project/Cemu", Exes = new[] { "Cemu.exe" }, Source = "github:cemu-project/Cemu", Asset = @"^cemu-[\d.]+-windows-x64\.zip$", Portable = new[] { @"portable\" } },
      new Emulator { Id = "azahar", Name = "Azahar", Plays = "Nintendo 3DS", Licence = "GPL-3.0", Home = "https://azahar-emu.org/", Code = "https://github.com/azahar-emu/azahar", Exes = new[] { "azahar.exe" }, Source = "github:azahar-emu/azahar", Asset = @"^azahar-windows-msvc-[\d.]+\.zip$", Portable = new[] { @"user\" }, Hashed = true, Note = "Pick your controller in it once: Emulation, Configure, Controls, Auto Map." },
      new Emulator { Id = "xenia", Name = "Xenia Canary", Plays = "Xbox 360", Licence = "BSD-3-Clause", Home = "https://xenia.jp/", Code = "https://github.com/xenia-canary/xenia-canary", Exes = new[] { "xenia_canary.exe" }, Source = "github:xenia-canary/xenia-canary", Asset = @"^xenia_canary_windows\.7z$", Portable = new[] { "portable.txt" }, Hashed = true, Dated = true, Runtime = true, Early = true },
      new Emulator { Id = "vita3k", Name = "Vita3K", Plays = "PS Vita", Licence = "GPL-2.0", Home = "https://vita3k.org/", Code = "https://github.com/Vita3K/Vita3K", Exes = new[] { "Vita3K.exe" }, Source = "github:Vita3K/Vita3K-builds", Asset = @"^vita3k-.*windows-x86_64\.7z$", Portable = new[] { @"portable\" }, Hashed = true, Runtime = true, Early = true },
      new Emulator { Id = "shadps4", Name = "shadPS4", Plays = "PlayStation 4", Licence = "GPL-2.0-or-later", Home = "https://shadps4.net/", Code = "https://github.com/shadps4-emu/shadPS4", Exes = new[] { "shadPS4.exe" }, Source = "github:shadps4-emu/shadPS4", Asset = @"^shadps4-win64-sdl-[\d.]+\.zip$", Portable = new[] { @"user\" }, Hashed = true, Runtime = true, Early = true },
    };
    public static readonly Core[] Cores = {
      C("mesen", "Mesen", "GPL-3.0"), C("nestopia", "Nestopia", "GPL-2.0"), C("snes9x", "Snes9x", "free, non-commercial"), C("bsnes", "bsnes", "GPL-3.0"), C("mupen64plus_next", "Mupen64Plus-Next", "GPL-2.0"), C("parallel_n64", "ParaLLEl N64", "GPL-2.0"),
      C("gambatte", "Gambatte", "GPL-2.0"), C("mgba", "mGBA core", "MPL-2.0"), C("melondsds", "melonDS DS", "GPL-3.0"), C("mednafen_vb", "Beetle VB", "GPL-2.0"), C("genesis_plus_gx", "Genesis Plus GX", "free, non-commercial"), C("picodrive", "PicoDrive", "free, non-commercial"),
      C("mednafen_saturn", "Beetle Saturn", "GPL-2.0"), C("flycast", "Flycast core", "GPL-2.0"), C("pcsx_rearmed", "PCSX ReARMed", "GPL-2.0"), C("swanstation", "SwanStation", "GPL-3.0"), C("stella", "Stella", "GPL-2.0"), C("prosystem", "ProSystem", "GPL-2.0"),
      C("handy", "Handy", "Zlib"), C("mednafen_pce_fast", "Beetle PCE Fast", "GPL-2.0"), C("mednafen_ngp", "Beetle NeoPop", "GPL-2.0"), C("mednafen_wswan", "Beetle WonderSwan", "GPL-2.0"),
    };
    static Core C(string id, string name, string licence) => new Core { Id = id, Name = name, Licence = licence };
    public static Emulator Get(string id) => All.FirstOrDefault(e => e.Id == id);
    public static Core GetCore(string id) => Cores.FirstOrDefault(c => c.Id == id);
    public static string EngineEmulator(string engine) => engine.Split(':')[0];
    public static string EngineCore(string engine) => engine.Contains(":") ? engine.Split(':')[1] : null;
    public static string EngineName(string engine) { var c = EngineCore(engine); return Get(EngineEmulator(engine)).Name + (c == null ? "" : " (" + (GetCore(c)?.Name ?? c) + ")"); }
  }
}
