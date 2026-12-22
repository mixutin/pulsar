using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Pulsar {
  partial class Ui {
    GameGrid grid; TextBox search; string query = "", filter = "all";
    readonly Dictionary<string, string> pictures = new Dictionary<string, string>();
    /// <summary>Looking for a picture touches the disk, so each answer is kept until something changes.</summary>
    string Picture(Game g) { if (!pictures.TryGetValue(g.id, out var p)) pictures[g.id] = p = covers.Local(g, s.emulators); return p; }
    IEnumerable<Game> Mine => s.games.Where(g => !g.hidden);

    static string Span(long seconds) => seconds < 60 ? "less than a minute" : seconds < 3600 ? seconds / 60 + " min" : seconds / 3600 + " h" + (seconds / 60 % 60 > 0 ? " " + seconds / 60 % 60 + " min" : "");
    static string Ago(DateTime t) { int d = (int)(DateTime.Now.Date - t.ToLocalTime().Date).TotalDays; return d <= 0 ? "today" : d == 1 ? "yesterday" : d < 14 ? d + " days ago" : t.ToLocalTime().ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture); }
    static string Played(Game g) => g.plays == 0 ? "Not played yet" : "Played for " + Span(g.seconds) + ", last " + Ago(g.LastPlayed);
    Tile NewTile() { var t = new Tile(St("Cover")); t.Click += (o, e) => { GamePage(t.Game); Calm(); }; t.ContextMenu = null; t.PreviewKeyDown += (o, e) => { if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.None) { Favourite(t.Game); e.Handled = true; } }; return t; }
    /// <summary>People double-click covers out of habit. The second click must not land on a button of the page that just opened.</summary>
    async void Calm() { var h = Get<Grid>("Host"); h.IsHitTestVisible = false; await Task.Delay(350); h.IsHitTestVisible = true; }
    void Favourite(Game g) { g.favourite = !g.favourite; Changed(); Tell(g.favourite ? g.title + " is a favourite now." : g.title + " isn't a favourite any more."); Again(); }

    // ---- home ----
    UIElement Home() {
      var p = new StackPanel { Margin = new Thickness(36, 14, 36, 36) }; var games = Mine.Where(g => !g.missing).ToList(); var last = games.Where(g => g.plays > 0).OrderByDescending(g => g.LastPlayed).FirstOrDefault() ?? games.OrderByDescending(g => g.favourite).ThenByDescending(g => g.AddedAt).FirstOrDefault(g => g.system != null);
      var hero = new StackPanel { MaxWidth = 560, MinHeight = 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 34, 0, 26) };
      if (last == null) {
        hero.Children.Add(T("All your old games in one place", "H1")); hero.Children.Add(T("Show Pulsar where your own game files are. It works out what they are, gets the emulators they need, and starts them with one press.", "Note", 16, Br("Ink"), 0, 14, 0, 24));
        hero.Children.Add(Wrap(Bt("Add a game folder", "Main", AddFolder), Bt("See emulators", "Plain", () => Open("Emulators")))); hero.Children.Add(T("Pulsar doesn't come with games or BIOS files and can't find any for you. It only reads your files and never moves, renames or deletes them.", "Note", 13, null, 0, 16)); if (s.folders.Count > 0) hero.Children.Add(T("Nothing was found in your folders yet. You can add another one, or scan again from Settings.", "Note", 13, Br("Warm"), 0, 8)); p.Children.Add(hero); return Rolled(p);
      }
      var h = T(last.title, "H1"); h.MaxHeight = 150; h.TextTrimming = TextTrimming.CharacterEllipsis; hero.Children.Add(h); hero.Children.Add(T(last.Console?.Name + (last.plays > 0 ? ". " + Played(last) + "." : ". Ready when you are."), "Note", 16, Br("Ink"), 0, 10, 0, 24));
      hero.Children.Add(Wrap(Bt(last.plays > 0 ? "Keep playing" : "Play", "Main", () => Play(last), "Play " + last.title), Bt("Details", "Plain", () => GamePage(last), "Details of " + last.title))); p.Children.Add(hero);
      Shelf(p, "Recently played", games.Where(g => g.plays > 0 && g != last).OrderByDescending(g => g.LastPlayed)); Shelf(p, "Favourites", games.Where(g => g.favourite).OrderBy(g => Names.Sort(g.title))); Shelf(p, "New here", games.Where(g => g.plays == 0 && g != last).OrderByDescending(g => g.AddedAt).ThenBy(g => g.title)); return Rolled(p);
    }
    /// <summary>One row with as many games as fit.</summary>
    void Shelf(StackPanel into, string title, IEnumerable<Game> games) {
      var l = games.Take(12).ToList(); if (l.Count == 0) return; into.Children.Add(T(title, "H2", 0, null, 0, 14, 0, 12)); var row = new Canvas { ClipToBounds = false }; into.Children.Add(row);
      row.SizeChanged += (o, e) => { if (!e.WidthChanged) return; const double gap = 18; int n = Math.Max(2, (int)((e.NewSize.Width + gap) / (168 + gap))); double w = Math.Floor((e.NewSize.Width - gap * (n - 1)) / n), t = Math.Floor(w * 1.34) + 54; row.Height = t; while (row.Children.Count < Math.Min(n, l.Count)) { var x = NewTile(); x.Show(l[row.Children.Count], Picture(l[row.Children.Count])); row.Children.Add(x); } for (int i = 0; i < row.Children.Count; i++) { var x = (Tile)row.Children[i]; x.Visibility = i < n ? Visibility.Visible : Visibility.Collapsed; x.Width = w; x.Height = t; Canvas.SetLeft(x, i * (w + gap)); } };
    }

    // ---- library ----
    IEnumerable<Game> Sorted(IEnumerable<Game> g) { switch (s.options.sort) { case "played": return g.OrderByDescending(x => x.LastPlayed).ThenBy(x => Names.Sort(x.title)); case "time": return g.OrderByDescending(x => x.seconds).ThenBy(x => Names.Sort(x.title)); case "added": return g.OrderByDescending(x => x.AddedAt).ThenBy(x => Names.Sort(x.title)); case "console": return g.OrderBy(x => x.Console?.Name ?? "~").ThenBy(x => Names.Sort(x.title)); default: return g.OrderBy(x => Names.Sort(x.title), StringComparer.CurrentCultureIgnoreCase); } }
    static readonly string[] sorts = { "title", "played", "time", "added", "console" }, sortNames = { "Name", "Last played", "Most played", "Newest", "Console" };
    UIElement LibraryPage() {
      var games = Mine.ToList(); if (games.Count == 0) return Home(); var d = new DockPanel { Margin = new Thickness(36, 14, 24, 0) }; var top = new StackPanel { Margin = new Thickness(0, 0, 12, 4) }; DockPanel.SetDock(top, Dock.Top); d.Children.Add(top);
      var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 14) }; int now = Math.Max(0, Array.IndexOf(sorts, s.options.sort)); var sort = Bt("Sort: " + sortNames[now], "Plain", async () => { int i = await Pick("Sort games by", null, sortNames, Array.IndexOf(sorts, s.options.sort)); if (i >= 0) { s.options.sort = sorts[i]; Changed(); Again(); } }); DockPanel.SetDock(sort, Dock.Right); sort.Margin = new Thickness(12, 0, 0, 0); bar.Children.Add(sort);
      search = new TextBox { Text = query, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Stretch }; AutomationProperties.SetName(search, "Search games"); var hint = T("Search games", null, 15, Br("Soft"), 12, 0); hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; var box = new Grid { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left }; box.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 260 }); box.Children.Add(search); box.Children.Add(hint); hint.Visibility = query == "" ? Visibility.Visible : Visibility.Collapsed; bar.Children.Add(box); top.Children.Add(bar);
      var chips = new WrapPanel(); top.Children.Add(chips); var counts = games.GroupBy(g => g.system ?? "").ToDictionary(g => g.Key, g => g.Count()); var choices = new List<(string, string, int)> { ("all", "All", games.Count) }; int fav = games.Count(g => g.favourite); if (fav > 0) choices.Add(("fav", "Favourites", fav)); choices.AddRange(Systems.All.Where(x => counts.ContainsKey(x.Id)).Select(x => (x.Id, x.Name, counts[x.Id]))); if (counts.ContainsKey("")) choices.Add(("", "Which console?", counts[""])); if (choices.All(c => c.Item1 != filter)) filter = "all";
      var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(-12, 0, 0, 0) }; var none = T("", "Note", 15, null, 12, 30); none.Visibility = Visibility.Collapsed; var inside = new Grid(); inside.Children.Add(none); grid = new GameGrid(scroll, NewTile, Picture) { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 14, 24, 20) }; inside.Children.Add(grid); scroll.Content = inside; d.Children.Add(scroll); var g0 = grid;
      void fill() { var q = Names.Key(query).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); var l = Sorted(games.Where(g => (filter == "all" || filter == "fav" && g.favourite || filter == (g.system ?? "") && filter != "fav") && (q.Length == 0 || q.All(w => (Names.Key(g.title + " ") + " " + Names.Key((g.Console?.Name ?? "") + " ") + " " + (g.Console?.Short ?? "").ToLowerInvariant()).Contains(w))))).ToList(); g0.Set(l); scroll.ScrollToTop(); none.Text = "No games match \"" + query + "\"."; none.Visibility = l.Count == 0 ? Visibility.Visible : Visibility.Collapsed; }
      foreach (var c in choices) { var r = new RadioButton { Style = St("Chip"), GroupName = "chips", IsChecked = c.Item1 == filter, Content = Row(T(c.Item2), T(c.Item3.ToString(), null, 12.5, null, 7, 1)) }; ((TextBlock)((StackPanel)r.Content).Children[1]).Opacity = .7; AutomationProperties.SetName(r, c.Item2 + ", " + c.Item3); string id = c.Item1; r.Checked += (o, e) => { if (filter == id) return; filter = id; fill(); }; chips.Children.Add(r); }
      search.TextChanged += (o, e) => { query = ((TextBox)o).Text; hint.Visibility = query == "" ? Visibility.Visible : Visibility.Collapsed; fill(); }; search.PreviewKeyDown += (o, e) => { if (e.Key == Key.Down || e.Key == Key.Enter) { g0.Go(0); e.Handled = true; } }; fill(); return d;
    }

    // ---- one game ----
    void GamePage(Game g) {
      string from = page; int place = grid?.Index ?? 0; double y = Scroller()?.VerticalOffset ?? 0; if (open == null) back = () => { Open(from); if (grid != null) { Window.UpdateLayout(); int i = grid.Games.FindIndex(x => x.id == g.id); if (i >= 0) grid.Go(i); } else { Window.UpdateLayout(); Scroller()?.ScrollToVerticalOffset(y); } }; open = g; grid = null; Space.Stage(false);
      var all = new StackPanel { Margin = new Thickness(36, 8, 36, 36), MaxWidth = 1120, HorizontalAlignment = HorizontalAlignment.Left }; var b = Bt("Back", "Link", () => back()); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-4, 0, 0, 14); all.Children.Add(b);
      var d = new Grid(); d.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); d.ColumnDefinitions.Add(new ColumnDefinition()); all.Children.Add(d); var pic = new Grid { Width = 250, Height = 335, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 34, 20) }; Tile.Fill(pic, g, Picture(g), 520); AutomationProperties.SetName(pic, "Cover of " + g.title); d.Children.Add(pic); all.SizeChanged += (o, e) => { double w = e.NewSize.Width < 700 ? 160 : 250; pic.Width = w; pic.Height = w * 1.34; };
      var r = new StackPanel { MinWidth = 300 }; Grid.SetColumn(r, 1); d.Children.Add(r); r.Children.Add(T(g.title, "H1", 36)); ((TextBlock)r.Children[0]).LineHeight = 40; r.Children.Add(T((g.Console?.Name ?? "Unknown console") + ". " + Played(g) + ".", "Note", 15.5, Br("Ink"), 0, 8, 0, 20)); var engine = Launcher.Engine(s, g);
      if (g.missing) r.Children.Add(Panel(T("The file isn't where it was: " + g.path + ". If it's on another drive, connect it and scan again.", "Note", 0, Br("Warm"))));
      r.Children.Add(Wrap(g.missing ? Bt("Scan again", "Main", () => Scan(true)) : Bt("Play", "Main", () => Play(g), "Play " + g.title), Bt(g.favourite ? "♥  Favourite" : "♡  Favourite", "Plain", () => Favourite(g), g.favourite ? "Remove from favourites" : "Add to favourites")));
      if (g.discs != null) { r.Children.Add(T("Start with", "H3", 0, null, 0, 8, 0, 8)); var w = new WrapPanel(); for (int i = 0; i < g.discs.Count; i++) { int n = i; var x = new RadioButton { Style = St("Chip"), GroupName = "discs", Content = "Disc " + (i + 1), IsChecked = g.disc == i }; AutomationProperties.SetName(x, "Disc " + (i + 1)); x.Checked += (o, e) => { g.disc = n; Changed(); }; w.Children.Add(x); } r.Children.Add(w); }
      var facts = new StackPanel(); void fact(string name, UIElement value) { var f = new DockPanel { Margin = new Thickness(0, 7, 0, 7) }; var n = T(name, "Note"); n.Width = 110; n.VerticalAlignment = VerticalAlignment.Center; f.Children.Add(n); f.Children.Add(value); facts.Children.Add(f); }
      Button change(string text, Action a, string name) { var x = Bt(text, "Plain", a, name); x.Padding = new Thickness(12, 5, 12, 6); x.HorizontalAlignment = HorizontalAlignment.Left; return x; }
      fact("Console", change(g.Console?.Name ?? "Pick a console", () => PickConsole(g), "Console: " + (g.Console?.Name ?? "unknown"))); if (engine != null) fact("Plays in", change(Emulators.EngineName(engine) + (g.engine == null ? "" : "  (only this game)"), () => PickEngine(g), "Plays in " + Emulators.EngineName(engine)));
      if (engine != null) { var i = Emu(engine); var need = i == null ? null : Firmware.Missing(i, Emulators.EngineCore(engine), g.system); if (i == null) fact("Needed", T(Emulators.Get(Emulators.EngineEmulator(engine)).Name + " isn't installed yet. Pressing Play sorts that out.", "Note", 0, Br("Ink"))); else if (need != null) fact("Needed", change("Add a BIOS or firmware file", () => { var t = TellNeed(need, i, false); }, "Add a BIOS or firmware file")); }
      fact("Name", change("Rename in Pulsar", async () => { var n = await Type("Name", "This only changes the name in Pulsar, not your file.", g.title); if (!string.IsNullOrEmpty(n) && n != g.title) { g.title = n; g.ownTitle = true; Changed(); Again(); } }, "Rename in Pulsar")); fact("Cover", Row(change("Pick a picture", () => { var f = PickFile("Pick a cover", "Pictures|*.png;*.jpg;*.jpeg"); if (f == null) return; try { g.cover = covers.Keep(g, f); pictures.Remove(g.id); Changed(); Again(); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Tell("Couldn't use that picture: " + e.Message, true); } }, "Pick a cover picture"), g.cover == null ? new Border() : (UIElement)change("Use the usual one", () => { g.cover = null; pictures.Remove(g.id); Changed(); Again(); }, "Use the usual cover")));
      if (g.full != null) fact("Known as", T(g.full, "Note", 0, Br("Ink"))); if (g.serial != null) fact("Number", T(g.serial, "Note", 0, Br("Ink"))); fact("File", T(g.path, "Note", 0, Br("Ink"))); facts.Children.Add(Wrap(change("Show in folder", () => Folder(null, g.path), "Show in folder"), change("Hide from library", () => { g.hidden = true; Changed(); Tell(g.title + " is hidden. Your file is still there. Settings can bring it back."); back(); }, "Hide from library"))); ((FrameworkElement)facts.Children[facts.Children.Count - 1]).Margin = new Thickness(0, 10, 0, -6);
      var card = Panel(facts); card.Margin = new Thickness(0, 14, 0, 0); r.Children.Add(card); Show(Rolled(all));
    }
    async void PickConsole(Game g) { int i = await Pick("Which console is this for?", g.title, Systems.All.Select(x => x.Name).ToList(), Array.IndexOf(Systems.All, g.Console)); if (i < 0) return; g.system = Systems.All[i].Id; g.ownSystem = true; g.engine = null; g.full = null; pictures.Remove(g.id); Changed(); Again(); }
    async void PickEngine(Game g) {
      var e = g.Console.Engines.ToList(); var names = new List<string> { "Same as other " + g.Console.Name + " games" }; names.AddRange(e.Select(x => Emulators.EngineName(x) + (Emu(x) == null ? "  (not installed)" : ""))); int i = await Pick("Play " + g.title + " in", "This only counts for this game. Settings has the choice for the whole console.", names, g.engine == null ? 0 : e.IndexOf(g.engine) + 1); if (i < 0) return; g.engine = i == 0 ? null : e[i - 1]; Changed(); Again();
    }
    Installed Emu(string engine) => s.emulators.FirstOrDefault(i => i.id == Emulators.EngineEmulator(engine) && i.There);
  }
}
