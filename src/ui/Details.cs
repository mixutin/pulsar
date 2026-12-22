using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Pulsar {
  /// <summary>What a game is about: looking it up in the background, showing it, and letting the user pick and edit.</summary>
  partial class Ui {
    Dictionary<string, About> notes = new Dictionary<string, About>(); readonly TaskCompletionSource<bool> notesHere = new TaskCompletionSource<bool>(); readonly DispatcherTimer notesSave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; bool notesNew, notesLoaded; Task notesWriting;
    string NotesFile => Path.Combine(data, "details.json"); About Note(Game g) => notes.TryGetValue(g.id, out var a) ? a : null;
    async Task LoadNotes() {
      notesSave.Tick += async (o, e) => { notesSave.Stop(); if (!notesNew || !notesLoaded) return; notesNew = false; var copy = new Dictionary<string, About>(notes); try { await (notesWriting = Task.Run(() => Store.Write(NotesFile, copy))); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { notesNew = true; Program.Log(x); } };
      // Another program can hold the file. Going on without it would write over what the user wrote, so this waits instead.
      Dictionary<string, About> l = null; for (bool said = false; l == null;) { try { l = await Task.Run(() => Store.ReadNotes(NotesFile)); } catch (Problem p) { if (closing) return; if (!said) Tell(p.Message, true); said = true; await Task.Delay(3000); } } foreach (var x in l) notes[x.Key] = x.Value; notesLoaded = true; notesHere.TrySetResult(true); if (open != null && sheet == null) Again();
    }
    void SaveNotes() { notesNew = true; if (!notesSave.IsEnabled) notesSave.Start(); }
    void NotesNow() { notesSave.Stop(); if (!notesLoaded || !notesNew && notesWriting?.IsCompleted != false) return; notesNew = false; try { Store.Write(NotesFile, notes); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log(e); } }
    void Set(Game g, About a) { a.path = g.path; notes[g.id] = a; SaveNotes(); }

    // ---- looking things up ----
    bool learning, learnMore; Catalogs Lists => new Catalogs(Path.Combine(data, "titles")); bool wikiDown; bool Igdb => !string.IsNullOrEmpty(s.options.igdbId) && s.options.igdbSecret != null;
    /// <summary>One console at a time on a slow lane, so the library stays quick. Waits while a game runs.</summary>
    async Task Learn() {
      if (learning) { learnMore = true; return; } learning = true; try {
        await notesHere.Task; do {
          learnMore = false; Adopt(); foreach (var c in s.games.Where(g => !g.missing).Select(g => g.Console).Where(c => c != null).Distinct().ToList()) {
            while (playing != null && !closing) await Task.Delay(2000); if (closing) return; if (s.options.titles) { Busy("Looking up details: " + c.Name); await Lists.Renew(c, CancellationToken.None); } string ed = s.options.titles ? Lists.Edition(c) : ""; var games = s.games.Where(g => g.system == c.Id && !g.missing).Select(g => g.Copy()).ToList(); var now = new Dictionary<string, About>(notes); bool lists = s.options.titles;
            var r = await Slow(() => Matching.Run(c, games, now, () => lists ? Lists.Load(c) : null, ed, CancellationToken.None)); bool shown = false; foreach (var x in r) if (!notes.TryGetValue(x.Key, out var a) || now.TryGetValue(x.Key, out var b) && a == b) { notes[x.Key] = x.Value; shown |= open?.id == x.Key; } if (r.Count > 0) SaveNotes(); if (shown) Again(); Busy(null);
          }
          // Whole consoles without a genre or year in the lists. The others are asked about when their page is opened.
          var all = s.games; var byId = new Dictionary<string, Game>(); foreach (var id in all.Where(g => !g.missing && !g.hidden && g.Console != null).Select(g => g.id).ToList()) { if (byId.Count == 0 || all != s.games) { all = s.games; byId.Clear(); foreach (var x in all) byId[x.id] = x; } if (!byId.TryGetValue(id, out var g)) continue; var a = Note(g); if (a == null || a.Get("genre") != null || a.Get("released") != null) continue; while (playing != null && !closing) await Task.Delay(2000); if (closing || learnMore) break; Busy("Looking up details: " + g.title); if (!await AskWeb(g)) break; } Busy(null);
        } while (learnMore && !closing); if (page == "Library" && open == null && sheet == null) Again();
      } finally { learning = false; }
    }
    static Task<T> Slow<T>(Func<T> f) => Task.Factory.StartNew(() => { var t = Thread.CurrentThread; var was = t.Priority; t.Priority = ThreadPriority.BelowNormal; try { return f(); } finally { t.Priority = was; } }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    /// <summary>A folder that was off the list for a while comes back as new games. What the user wrote about them comes back too.</summary>
    void Adopt() { var here = new HashSet<string>(s.games.Select(g => g.id)); var lost = notes.Where(n => !here.Contains(n.Key)).ToList(); if (lost.Count == 0) return; var byPath = lost.Where(n => n.Value.Touched && n.Value.path != null).GroupBy(n => n.Value.path, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase); foreach (var g in s.games) if (!notes.ContainsKey(g.id) && byPath.TryGetValue(g.path, out var n)) { notes[g.id] = n.Value; notes.Remove(n.Key); } foreach (var n in lost) if (!n.Value.Touched) notes.Remove(n.Key); SaveNotes(); }

    readonly HashSet<string> asking = new HashSet<string>(); int failed; // in a row: one bad answer isn't a lost connection
    /// <summary>Fills the gaps from IGDB, when the user has a key, or from Wikipedia. False when there's no point in going on now.</summary>
    async Task<bool> AskWeb(Game g) {
      var a = Note(g); if (a == null || a.none || a.webHow == "user" || g.Console == null || asking.Contains(g.id) || !s.options.wiki && !Igdb) return true; string mark = (Igdb ? "igdb|" : "wiki|") + g.system + "|" + Names.Key(g.full ?? g.title ?? ""); if (a.asked != null && a.asked.StartsWith(mark + "|") && DateTime.TryParse(a.asked.Substring(mark.Length + 1), null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) && t > DateTime.UtcNow.AddDays(-90)) return true; if (wikiDown) return false;
      asking.Add(g.id); var d = new Dictionary<string, string>(); string site = null, link = null, called = null; List<string> pics = null; string title = g.full ?? g.title; try {
        if (Igdb) { var secret = Covers.Unlock(s.options.igdbSecret); if (secret != null) { var x = await covers.Tell(g, s.options.igdbId, secret, d, CancellationToken.None); if (x != null) { site = "IGDB"; link = x.Item1; called = x.Item2; pics = x.Item3; } } }
        if (site == null && s.options.wiki) { var h = await Wiki.Find(title, g.Console, d, CancellationToken.None); if (h != null) { site = "Wikipedia"; link = h.Link; called = h.Title; } }
      } catch (Exception e) when (e is Problem || e is IOException || e is UnauthorizedAccessException) { if (++failed < 3) return true; failed = 0; wikiDown = true; var again = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) }; again.Tick += (o, x) => { again.Stop(); wikiDown = false; }; again.Start(); return false; } finally { asking.Remove(g.id); }
      failed = 0; var live = s.games.FirstOrDefault(x => x.id == g.id); var n = Note(g)?.Copy(); if (live == null || n == null || n.none || n.webHow == "user" || live.system != g.system) return true; n.asked = mark + "|" + DateTime.UtcNow.ToString("o"); n.web = site == null ? null : d; n.site = site; n.link = link; n.page = called; n.pictures = pics; n.webHow = site == null ? null : live.full != null || n.how == "user" || Newer.NamesItself(live) ? "known" : "title"; Set(live, n); if (open?.id == g.id) Again(); return true;
    }

    // ---- on a game's page ----
    /// <summary>"Puzzle, 1994, 2 players"</summary>
    static string Line(About a) { if (a == null) return ""; var l = new List<string>(); if (a.Genres.Length > 0) l.Add(string.Join(", ", a.Genres.Take(3))); if (a.Year > 0) l.Add(a.Year.ToString()); if (a.Get("players") != null) l.Add(About.PlayersText(a.Get("players"))); return string.Join("  ·  ", l); }
    static readonly string[] fieldNames = { "Description", "Released", "Made by", "Published by", "Genre", "Players", "Region", "Languages" };
    bool wholeText; string textOf;
    void AboutPart(StackPanel into, Game g, Action<StackPanel, string, UIElement> fact, Func<string, Action, string, Button> change) {
      var a = Note(g); if (a != null && a.Get("description") == null || a != null && Igdb) _ = AskWeb(g); if (g.Console == null) return; if (textOf != g.id) { textOf = g.id; wholeText = false; } var d = a?.Get("description");
      if (a != null && a.Unsure) { var w = new StackPanel(); w.Children.Add(T("Found by name only: \"" + Names.Pretty((a.how == "title" ? a.entry : null) ?? a.page ?? a.entry ?? "") + "\". It could be another version, or another game with the same name.", "Note", 0, Br("Ink"), 0, 0, 0, 10)); var b = Wrap(change("That's the one", () => { var n = a.Copy(); if (n.how == "title") n.how = "user"; if (n.webHow == "title") n.webHow = "user"; Set(g, n); Again(); }, "That's the one"), change("Pick another", () => PickGame(g), "Pick another game")); w.Children.Add(b); b.Margin = new Thickness(0, 0, 0, -10); var p = Panel(w); p.BorderBrush = Br("Warm"); p.Margin = new Thickness(0, 10, 0, 4); into.Children.Add(p); }
      if (d != null) { bool cut = d.Length > 420 && !wholeText; string text = cut ? About.Cut(d) : d; var t = T(text, "Note", 15, Br("Ink"), 0, 12, 0, 4); t.LineHeight = 22; t.MaxWidth = 720; t.HorizontalAlignment = HorizontalAlignment.Left; into.Children.Add(t); if (d.Length > 420) { var m = Bt(cut ? "Show more" : "Show less", "Link", () => { wholeText = !wholeText; Again(); }, cut ? "Show more of the description" : "Show less of the description"); m.HorizontalAlignment = HorizontalAlignment.Left; m.Margin = new Thickness(-4, 0, 0, 4); into.Children.Add(m); } }
      var pics = (a?.pictures ?? new List<string>()).Where(File.Exists).Concat(Newer.Scenes(g)).Take(6).ToList(); if (pics.Count > 0) { var w = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (var f in pics) { var i = new Image { Height = 118, MaxWidth = 210, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); AutomationProperties.SetName(i, "Picture from " + g.title); var frame = new Border { Child = i, Margin = new Thickness(0, 0, 10, 10) }; string file = f; Pictures.Into(i, f, 420, () => w.Children.Remove(frame)); w.Children.Add(frame); } into.Children.Add(w); }
      var card = new StackPanel(); for (int i = 1; i < About.Fields.Length; i++) { var v = a?.Get(About.Fields[i]); if (v == null) continue; string f = About.Fields[i]; v = f == "released" ? About.Date(v) : f == "genre" ? string.Join(", ", a.Genres) : f == "players" ? About.PlayersText(v) : f == "region" || f == "developer" || f == "publisher" ? v.Replace(" / ", ", ") : v; if (v != "") fact(card, fieldNames[i], T(v, "Note", 0, Br("Ink"))); }
      if (card.Children.Count == 0 && d == null) card.Children.Add(T(a == null && learning ? "Looking for details." : a != null && a.none ? "You said none of the matches was right." : "No details found for this one.", "Note"));
      var from = a == null ? new string[0] : About.Fields.Select(a.From).Where(x => x != null).Distinct().ToArray(); var say = new List<string>(); if (from.Contains("list")) say.Add("libretro-database (CC BY-SA 4.0)" + (a.how == "sum" ? ", matched by checksum" : a.how == "number" ? ", matched by serial number" : a.how == "user" ? ", picked by you" : ", matched by name")); if (from.Contains("web")) say.Add(a.site == "Wikipedia" ? "Wikipedia (CC BY-SA 4.0, shortened) and Wikidata" : a.site); if (from.Contains("file")) say.Add("the game file"); if (from.Contains("own")) say.Add("you");
      if (say.Count > 0) card.Children.Add(T("From " + string.Join("; ", say) + ".", "Note", 12.5, null, 0, 8, 0, 4)); var row = Wrap(change("Edit details", () => EditDetails(g), "Edit details"), change("Pick the right game", () => PickGame(g), "Pick the right game"), from.Contains("web") && a.link != null ? (FrameworkElement)change("Open " + a.site, () => Web(a.link), "Open the page on " + a.site) : new Border()); row.Margin = new Thickness(0, 10, 0, -6); card.Children.Add(row); var box = Panel(card); box.Margin = new Thickness(0, 14, 0, 0); into.Children.Add(box);
    }
    async void EditDetails(Game g) {
      if (!notesLoaded) { Tell("The details are still loading. Try again in a moment."); return; }
      for (int at = 0; ;) {
        var a = Note(g) ?? new About(); var l = About.Fields.Select((f, i) => { var v = a.Get(f); if (v != null && f == "released") v = About.Date(v); return fieldNames[i] + ": " + (v == null ? "nothing yet" : v.Length > 60 ? v.Substring(0, 57) + "…" : v) + (a.From(f) == "own" ? "  (yours)" : ""); }).ToList(); if (a.own != null && a.own.Count > 0) l.Add("Undo all my edits"); at = await Pick("Edit details", "What you write here stays, whatever is looked up later. It's only about Pulsar, your file isn't changed.", l, at); if (at < 0) return;
        if (at == About.Fields.Length) { var n = (Note(g) ?? new About()).Copy(); n.own = null; Set(g, n); at = 0; Again(); continue; } string field = About.Fields[at]; bool mine = a.From(field) == "own"; var t = await Type(fieldNames[at], field == "released" ? "A year, or a date like 1994-03-21." : field == "players" ? "The most players at once, like 4." : field == "genre" ? "Put \" / \" between several genres." : mine ? "Leave it empty to go back to what was looked up." : null, a.Get(field) ?? "", field == "description" ? 4000 : 200); if (t == null) continue; if (t == (a.Get(field) ?? "") && !mine) continue; Set(g, (Note(g) ?? new About()).With(field, t)); Again();
      }
    }
    async void PickGame(Game g) {
      if (!notesLoaded) { Tell("The details are still loading. Try again in a moment."); return; }
      if (g.Console == null) { PickConsole(g); return; } string text = Names.Pretty(g.full ?? g.title); while (true) {
        text = await Type("Pick the right game", "Type a part of its name.", text, 120, "Search"); if (string.IsNullOrWhiteSpace(text)) return; var c = g.Console; bool lists = s.options.titles; string q = text; Busy("Searching"); var l = lists ? await Slow(() => Lists.Load(c)?.Search(q) ?? new List<string>()) : new List<string>(); var hits = new List<Wiki.Hit>(); string trouble = null; if (s.options.wiki) try { hits = (await Wiki.Search(q, c, CancellationToken.None)).Take(6).ToList(); } catch (Problem p) { trouble = p.Message; } Busy(null); if (closing) return;
        var names = l.Concat(hits.Select(h => h.Title + "  (Wikipedia)")).ToList(); names.Add("None of these"); names.Add("Search again"); int i = await Pick(names.Count == 2 ? "Nothing found" : "Which one is it?", names.Count == 2 ? trouble ?? "Try fewer words." : g.title + ", " + c.Name, names); if (i < 0) return; if (i == names.Count - 1) continue; About fresh() { var k = (Note(g) ?? new About()).Copy(); k.none = false; return k; } var n = fresh(); // taken again after every wait, so an edit made meanwhile stays
        if (i == names.Count - 2) { n.none = true; n.list = n.web = null; n.how = n.webHow = n.entry = n.page = n.link = n.site = n.asked = null; n.pictures = null; }
        else if (i < l.Count) { string e = l[i]; var d = await Slow(() => { var k = Lists.Load(c); var x = k?.Named(e); return x == null ? null : k.Tell(x, false); }); if (d == null) { Tell("That didn't work. Try again."); return; } n = fresh(); n.list = d; n.how = "user"; n.entry = e; if (n.webHow != "user") { n.web = null; n.webHow = n.page = n.link = n.site = n.asked = null; n.pictures = null; } }
        else { var h = hits[i - l.Count]; var d = new Dictionary<string, string>(); try { Busy("Asking Wikipedia"); await Wiki.Tell(h, c, d, CancellationToken.None); } catch (Problem p) { Tell(p.Message, true); return; } finally { Busy(null); } n = fresh(); n.web = d; n.webHow = "user"; n.site = "Wikipedia"; n.page = h.Title; n.link = h.Link; n.list = null; n.how = n.entry = null; /* the user knows better than any match */ }
        Set(g, n); Again(); Tell(n.none ? "Those details are gone. You can write your own." : "Got it."); return;
      }
    }

    // ---- filtering the library ----
    readonly Dictionary<string, string> only = new Dictionary<string, string>(); static readonly string[] kinds = { "Genre", "Year", "Players", "Region" }; static readonly string[] crowds = { "1 player", "2 or more", "3 or more", "5 or more" };
    bool Fits(Game g, string kind, string want) {
      var a = Note(g); if (a == null) return false; switch (kind) {
        case "Genre": return a.Genres.Contains(want); case "Region": return a.Regions.Contains(want); case "Year": return want.EndsWith("s") ? a.Year / 10 * 10 + "s" == want : a.Year.ToString() == want;
        default: int n = a.Players; return n > 0 && (want == crowds[0] ? n == 1 : n >= (want == crowds[1] ? 2 : want == crowds[2] ? 3 : 5)); }
    }
    bool Fits(Game g) => only.Count == 0 || only.All(o => Fits(g, o.Key, o.Value));
    async void Filter(List<Game> games) {
      while (true) {
        var l = kinds.Select(k => k + (only.TryGetValue(k, out var v) ? ": " + v : "")).ToList(); if (only.Count > 0) l.Add("Show all again"); int i = await Pick("Show only", null, l); if (i < 0) return; if (i == kinds.Length) { only.Clear(); Again(); return; } string kind = kinds[i];
        var c = new Dictionary<string, int>(); void add(string k) { c.TryGetValue(k, out int n); c[k] = n + 1; } foreach (var g in games) { var a = Note(g); if (a == null || only.Any(o => o.Key != kind && !Fits(g, o.Key, o.Value))) continue; if (kind == "Genre") foreach (var x in a.Genres) add(x); else if (kind == "Region") foreach (var x in a.Regions) add(x); else if (kind == "Players") { foreach (var x in crowds) if (Fits(g, kind, x)) add(x); } else if (a.Year > 0) { add(a.Year.ToString()); add(a.Year / 10 * 10 + "s"); } }
        var keys = (kind == "Players" ? crowds.Where(c.ContainsKey) : kind == "Year" ? c.Keys.OrderByDescending(k => k.EndsWith("s")).ThenByDescending(k => k) : c.Keys.OrderByDescending(k => c[k]).ThenBy(k => k)).ToList(); if (keys.Count == 0) { await Ask("Nothing to pick from", learning ? "Pulsar is still looking up your games. Try again in a moment." : "None of these games has that detail yet.", "OK"); continue; }
        bool on = only.TryGetValue(kind, out var now); var show = keys.Select(k => k + "  (" + c[k] + ")").ToList(); if (on) show.Insert(0, "Any"); int j = await Pick(kind, null, show, on ? keys.IndexOf(now) + 1 : -1); if (j < 0) continue; if (on && j == 0) only.Remove(kind); else only[kind] = keys[on ? j - 1 : j]; Again(); return;
      }
    }
  }
}
