using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Pulsar {
  /// <summary>
  /// Controllers, through the XInput that comes with Windows. Xbox controllers work as they are, PlayStation ones through DS4Windows or Steam.
  /// It listens only while the app is in front, so a game never shares its buttons with the app.
  /// </summary>
  class Pad {
    [Flags] public enum B : ushort { Up = 1, Down = 2, Left = 4, Right = 8, Start = 16, Back = 32, Lb = 256, Rb = 512, A = 4096, B_ = 8192, X = 16384, Y = 32768 }
    [StructLayout(LayoutKind.Sequential)] struct Raw { public uint Packet; public ushort Buttons; public byte Lt, Rt; public short Lx, Ly, Rx, Ry; }
    [DllImport("xinput1_4.dll")] static extern int XInputGetState(int n, out Raw s);
    readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) }; readonly bool[] there = new bool[4]; DateTime look, repeat, quit; B last; bool lt, rt, both; int rest; readonly string script = Environment.GetEnvironmentVariable("PULSAR_DATA") != null ? Environment.GetEnvironmentVariable("PULSAR_PAD") : null; // tests write button numbers in a file instead of taking over a real controller
    public Func<bool> Listening = () => true, Watching = () => false; public Action<B> Press = b => { }; public Action<int> Trigger = d => { }; public Action<double> Scroll = d => { }; public Action Quit = () => { }; public bool Connected { get; private set; }
    public void Start() { timer.Tick += (s, e) => Tick(); timer.Start(); }
    bool Read(out B b, out Raw all) {
      b = 0; all = default; bool any = false; var now = DateTime.UtcNow; bool search = now > look; if (search) look = now.AddSeconds(2); // asking for controllers that aren't there is slow
      if (script != null) { try { if (File.Exists(script)) { all.Buttons = (ushort)int.Parse(File.ReadAllText(script)); b = (B)all.Buttons; } } catch (Exception e) when (e is IOException || e is FormatException || e is OverflowException) { } return true; }
      try { for (int i = 0; i < 4; i++) { if (!there[i] && !search) continue; there[i] = XInputGetState(i, out var r) == 0; if (!there[i]) continue; any = true; b |= (B)r.Buttons; if (Math.Abs((int)r.Ry) > Math.Abs((int)all.Ry)) all.Ry = r.Ry; all.Lt = Math.Max(all.Lt, r.Lt); all.Rt = Math.Max(all.Rt, r.Rt); const int far = 18000; if (r.Lx < -far) b |= B.Left; if (r.Lx > far) b |= B.Right; if (r.Ly > far) b |= B.Up; if (r.Ly < -far) b |= B.Down; } }
      catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException) { timer.Stop(); }
      return any;
    }
    void Tick() {
      bool mine = Listening(), watch = !mine && Watching(); if (!mine && !watch) { last = (B)0xFFFF; return; } Connected = Read(out var b, out var r); var now = DateTime.UtcNow;
      if (watch) { bool hold = (b & (B.Back | B.Start)) == (B.Back | B.Start); if (hold && !both) quit = now.AddSeconds(2); both = hold; if (hold && now > quit) { quit = DateTime.MaxValue; Quit(); } last = (B)0xFFFF; return; }
      // Buttons still held from before, such as in a game that just closed, don't count.
      if (last == (B)0xFFFF) { rest = 8; last = b; } if (rest > 0) { if (b == 0) rest--; last = b; return; }
      var fresh = b & ~last; last = b; const B way = B.Up | B.Down | B.Left | B.Right; if ((fresh & way) != 0) repeat = now.AddMilliseconds(380); else if ((b & way) != 0 && now > repeat) { fresh |= b & way; repeat = now.AddMilliseconds(95); }
      foreach (var k in new[] { B.Up, B.Down, B.Left, B.Right, B.A, B.B_, B.X, B.Y, B.Lb, B.Rb, B.Start, B.Back }) if ((fresh & k) != 0) Press(k); bool l = r.Lt > 120, t = r.Rt > 120; if (l && !lt) Trigger(-1); if (t && !rt) Trigger(1); lt = l; rt = t; if (Math.Abs((int)r.Ry) > 9000) Scroll(-r.Ry / 32768.0 * 26);
    }
  }
}
