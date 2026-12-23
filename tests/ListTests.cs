// Hallow Updates 1.4 tests: a clearer update list - the kind of change, "What's new" from the manifest, the total download, search,
// sort, Undo for skip / ignore, keyboard shortcuts, a big made-up list. Fake winget only; nothing real is touched.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace HallowUpdates.Tests
{
    public static partial class Run
    {
        static void ClearerList()
        {
            // ---- the kind of change, from the two version numbers
            Ok(Changes.Kind("144.0.1", "145.0") == ChangeKind.Major && Changes.Kind("24.08", "25.01") == ChangeKind.Major, "kind: the first number changes = major");
            Ok(Changes.Kind("8.7", "8.8.6") == ChangeKind.Minor && Changes.Kind("14.40.33810.0", "14.44.35211.0") == ChangeKind.Minor && Changes.Kind("3.25", "3.26") == ChangeKind.Minor, "kind: the second number = minor");
            Ok(Changes.Kind("3.12.6", "3.12.10") == ChangeKind.Patch && Changes.Kind("1.2.74.477.0", "1.2.76.298.0") == ChangeKind.Patch && Changes.Kind("1.0.9211", "1.0.9214") == ChangeKind.Patch, "kind: the third number = a small fix (numbers compared as numbers: 6 < 10)");
            Ok(Changes.Kind("1.2.3.4", "1.2.3.5") == ChangeKind.Build && Changes.Kind("1.2", "1.2.0.1") == ChangeKind.Build, "kind: a later number = a build (missing parts count as 0)");
            Ok(Changes.Kind("2026.01.13-e6eb932", "2026.11.23-8717529") == ChangeKind.Dated, "kind: calendar versions say when, not how much (\"New release\")");
            Ok(Changes.Kind("< 175.2.0.13423", "175.2.0.13423") == ChangeKind.Unknown && Changes.Kind("Unknown", "2.0") == ChangeKind.Unknown && Changes.Kind(null, "2.0") == ChangeKind.Unknown && Changes.Kind("2.0", "1.9") == ChangeKind.Unknown && Changes.Kind("1.2-beta", "1.2") == ChangeKind.Unknown && Changes.Kind("abc", "def") == ChangeKind.Unknown, "kind: a range, Unknown, missing, going down, same numbers or no numbers = say nothing");
            Ok(Changes.Kind("v1.4", "v2.0") == ChangeKind.Major && Changes.Kind("1.99999999999999999999", "2.0") == ChangeKind.Major, "kind: a leading v, a huge number part");
            Ok(Changes.Label(ChangeKind.Major) == "Major update" && Changes.Label(ChangeKind.Patch) == "Small fix" && Changes.Label(ChangeKind.Unknown) == null, "kind: the words on a row");
            Ok(Changes.Kind(new Pkg { Version = "Unknown", Available = "2.0" }) == ChangeKind.Unknown, "kind: an unknown installed version says nothing");

            // ---- "What's new": the manifest's Release Notes text
            var show = Demo.ShowText("Demo", "Demo.App", "2.0", "https://downloads.example.invalid/demo.exe", "https://notes.example.invalid/demo/2.0", "New\n- One\n\n- Two");
            var d = DetailsParse.Show(show);
            Ok(d.ReleaseNotes == "New\n- One\n\n- Two" && d.ReleaseNotesUrl == "https://notes.example.invalid/demo/2.0" && d.InstallerUrl == "https://downloads.example.invalid/demo.exe", "winget show: the indented Release Notes text, and the links as before");
            d = DetailsParse.Show("Version: 2.0\r\nRelease Notes: Just one line.\r\nInstaller:\r\n  Installer Url: https://x.example.invalid/a.exe\r\n");
            Ok(d.ReleaseNotes == "Just one line." && d.InstallerUrl == "https://x.example.invalid/a.exe", "winget show: notes on the key's own line end at the next key");
            d = DetailsParse.Show("Release Notes:\r\nRelease Notes Url: https://n.example.invalid/\r\n");
            Ok(d.ReleaseNotes == null && d.ReleaseNotesUrl == "https://n.example.invalid/", "winget show: empty notes = none; Release Notes Url isn't mistaken for notes");
            d = DetailsParse.Show(Demo.ShowText("Demo", "Demo.App", "2.0", null, null));
            Ok(d.ReleaseNotes == null, "no notes in the manifest: none");
            bool cut;
            Ok(Changes.Tidy("## Hello\n* one\n- **two**\n\n\n\nthree", out cut) == "Hello\n\u2022 one\n\u2022 two\n\nthree" && !cut, "tidy: headings, bullets and bold made plain; blank runs become one");
            var many = string.Join("\n", Enumerable.Range(1, 40).Select(i => "line " + i));
            var t = Changes.Tidy(many, out cut);
            Ok(cut && t.Split('\n').Length == Changes.MaxLines && t.EndsWith("\u2026"), "tidy: long notes are shortened (and say so)");
            t = Changes.Tidy(new string('x', 5000), out cut);
            Ok(cut && t.Length <= Changes.MaxChars + 2, "tidy: one very long line is shortened too");
            Ok(Changes.Tidy("  \n ", out cut) == null && Changes.Tidy(null, out cut) == null, "tidy: nothing = null");

            // ---- the total download
            var a = new Pkg { Name = "A", SizeBytes = 50L * 1024 * 1024 }; var b = new Pkg { Name = "B", SizeBytes = 25L * 1024 * 1024 }; var u = new Pkg { Name = "U" };
            int unknown;
            Ok(Changes.TotalSize(new[] { a, b, u }, out unknown) == 75L * 1024 * 1024 && unknown == 1, "total: known sizes added up, unknown ones counted");
            Ok(Changes.SizeLine(new[] { a, b }) == "75 MB to download" && Changes.SizeLine(new[] { a, u }) == "50 MB to download (+1 not known)" && Changes.SizeLine(new[] { u }) == "" && Changes.SizeLine(new Pkg[0]) == "", "total: the words (nothing said when no size is known)");

            // ---- search and sort
            var list = new List<Pkg> {
                new Pkg { Name = "Mozilla Firefox", Id = "Mozilla.Firefox", Version = "144.0", Available = "145.0", Source = "winget", SizeBytes = 70 },
                new Pkg { Name = "7-Zip", Id = "7zip.7zip", Version = "24.08", Available = "24.09", Source = "winget", SizeBytes = 2 },
                new Pkg { Name = "Spotify", Id = "9NCBCSZSJRSB", Version = "1.2.3", Available = "1.2.4", Source = "msstore" },
                new Pkg { Name = "Discord", Id = "Discord.Discord", Version = "1.0", Available = "2.0", Source = "winget", Section = Section.Explicit, SizeBytes = 90 } };
            Ok(Changes.Filter(list, "fire").Count == 1 && Changes.Filter(list, "FIREFOX mozilla").Count == 1 && Changes.Filter(list, "firefox zip").Count == 0, "search: every word must match, any case");
            Ok(Changes.Filter(list, "store").Single().Name == "Spotify" && Changes.Filter(list, "7zip.7").Single().Name == "7-Zip" && Changes.Filter(list, "  ").Count == 4, "search: ids and sources too; blank = everything");
            Ok(string.Join(",", Changes.Sort(list, "name").Select(p => p.Name)) == "7-Zip,Mozilla Firefox,Spotify,Discord", "sort by name: explicit-targeting apps after the rest (as before)");
            Ok(string.Join(",", Changes.Sort(list, "size").Select(p => p.Name)) == "Discord,Mozilla Firefox,7-Zip,Spotify", "sort by size: biggest first, unknown last");
            Ok(string.Join(",", Changes.Sort(list, "change").Select(p => p.Name)) == "Discord,Mozilla Firefox,7-Zip,Spotify", "sort by change: major first, then small fixes");
            Ok(Changes.NormalizeSort("bogus") == "name" && Changes.NormalizeSort(null) == "name" && new UpdatesSettings().SortBy == "name", "sort: unknown / missing = name (older settings files load fine)");
            var old = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<UpdatesSettings>("{\"Look\":\"dark\",\"Ignored\":[]}");
            Ok(old.SortBy == "name", "a 1.3 settings.json loads with the name order");

            // ---- the window: the demo PC
            var c = Demo12(false, null); c.ExtrasNow();
            Func<string, Pkg> by = id => c.Last.Items.First(p => p.Id == id);
            Ok(by("Mozilla.Firefox").ReleaseNotes == Demo.FirefoxNotes && by("Python.Python.3.12").ReleaseNotes == null, "controller: the notes reach the row's app (only where the manifest has them)");
            var w = new MainWindow(c); c.Win = w; w.Go("updates");
            var tx = Texts(w);
            Ok(tx.Contains("Major update") && tx.Contains("Python.Python.3.12  ·  App installer  ·  Small fix  ·  " + Fmt.Size(by("Python.Python.3.12").SizeBytes) + " download") && tx.Contains("New release"), "rows: a Major chip, the kind in words, then the size");
            var toggles = Tree(w).OfType<ToggleButton>().Where(x => (x.Content as string) == "What's new").ToList();
            Ok(toggles.Count == 2, "\"What's new\" only on rows whose manifest has notes");
            Ok(!tx.Contains("WHAT'S NEW IN 145.0"), "notes are closed at first");
            w.Expanded.Add(by("Mozilla.Firefox").Key); w.Rebuild(); tx = Texts(w);
            Ok(tx.Contains("WHAT'S NEW IN 145.0") && tx.Contains("\u2022 Tab groups can be named and coloured") && Tree(w).OfType<Button>().Any(x => (x.Content as string) == "Open the release notes page"), "opened: the notes under the row, with the release-notes page");
            var sel = w.Selected(); int un; var sum = Changes.TotalSize(sel, out un);
            Ok(tx.Contains(Fmt.Count(sel.Count, "app") + " selected  ·  " + Fmt.Size(sum) + " to download (+" + un + " not known)"), "the bottom bar adds up the ticked downloads");
            // search
            w.Query = "python"; w.Rebuild(); tx = Texts(w);
            Ok(tx.Contains("APPS  ·  1 OF " + c.Updatable.Count(p => !p.IsHallow)) && tx.Contains("Python 3.12.6 (64-bit)") && !tx.Contains("Mozilla Firefox (x64 en-US)"), "search: only matching rows, \"1 of 8\"");
            Ok(tx.Contains("not shown by the search") && Tree(w).OfType<Button>().Any(x => (x.Content as string) == "Select shown"), "search: ticked apps it hides are counted; Select all becomes Select shown");
            w.Query = "nothing-like-this"; w.Rebuild(); tx = Texts(w);
            Ok(tx.Contains("No update matches \"nothing-like-this\"") && Tree(w).OfType<Button>().Any(x => (x.Content as string) == "Clear search"), "search: an empty result says so, with Clear search");
            w.SearchBox.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Ok(w.Query == "", "Esc in the search box clears it");
            // Select shown + Ctrl+A
            w.Ticks.Clear(); w.Query = "zip"; w.Rebuild();
            Ok(w.Shortcut(Key.A, ModifierKeys.Control, false) && w.Ticks.Count == 1 && w.Ticks.Contains("7zip.7zip"), "Ctrl+A ticks only the apps shown");
            Ok(!w.Shortcut(Key.A, ModifierKeys.Control, true), "Ctrl+A inside the search box is left to the box");
            w.Query = ""; w.Go("history");
            Ok(w.Shortcut(Key.F, ModifierKeys.Control, false) && w.Page == "updates", "Ctrl+F goes to Updates (and the search box)");
            Ok(!w.Shortcut(Key.F, ModifierKeys.None, false), "plain keys aren't shortcuts");
            // sort
            c.S.SortBy = "size"; w.Rebuild();
            var names = Tree(w).OfType<TextBlock>().Where(x => x.FontSize == 13 && x.FontWeight == System.Windows.FontWeights.SemiBold).Select(x => x.Text).ToList();
            Ok(names.IndexOf("Mozilla Firefox (x64 en-US)") >= 0 && names.IndexOf("Mozilla Firefox (x64 en-US)") < names.IndexOf("Python 3.12.6 (64-bit)") && names.IndexOf("Python 3.12.6 (64-bit)") < names.IndexOf("7-Zip 24.08 (x64)"), "sort by size: Firefox (74 MB) before Python (26 MB) before 7-Zip (1.6 MB)");
            Ok(Tree(w).OfType<ToggleButton>().Any(x => (x.Content as string) == "Download size" && x.IsChecked == true), "the chosen order is the checked pill");
            c.S.SortBy = "name";
            // Undo for skip / ignore
            w.Ticks.Clear(); w.Ticks.Add("Mozilla.Firefox");
            c.S.Ignored.Add(new IgnoreRule { Id = "Mozilla.Firefox", Name = "Firefox", Version = "144.0" });
            var ff = by("Mozilla.Firefox");
            c.Ignore(ff, true);
            Ok(c.S.IsIgnored(ff) && !w.Ticks.Contains(ff.Key) && c.Message.StartsWith("Skipped Mozilla Firefox (x64 en-US) 145.0") && c.CanUndoIgnore, "skip: says what happened, with Undo");
            w.Rebuild();
            Ok(Tree(w).OfType<Button>().Any(x => (x.Content as string) == "Undo"), "the message bar has Undo");
            Ok(w.Shortcut(Key.Z, ModifierKeys.Control, false) && !c.S.IsIgnored(ff) && w.Ticks.Contains(ff.Key) && c.Message == null, "Ctrl+Z undoes it: shown again, ticked again");
            Ok(c.S.Ignored.Count(r => r.Id == "Mozilla.Firefox") == 1 && c.S.Ignored.First(r => r.Id == "Mozilla.Firefox").Version == "144.0", "undo brings back the rule the skip replaced");
            Ok(!c.UndoIgnore() && !c.CanUndoIgnore, "nothing left to undo");
            c.Ignore(ff, false);
            Ok(c.Message.Contains("every version") && c.CanUndoIgnore, "ignore (every version): with Undo too");
            c.Say("Something else happened.");
            Ok(!c.CanUndoIgnore, "Undo only while its own message shows");
            c.Unignore(ff.Key); c.S.Unignore("Mozilla.Firefox");
            // status: a count only
            var st = c.StatusJson();
            Ok(st.Contains("\"majorUpdates\":2") && !st.Contains("Firefox"), "status.json: majorUpdates (a count only - no names)");
            w.ClosingForQuit = true; w.Close();

            // ---- a big made-up list stays quick
            var rows = Enumerable.Range(0, 600).Select(i => new[] { "Demo App " + i.ToString("000"), "Demo.App" + i, "1." + (i % 7) + ".0", (i % 3 == 0 ? "2." : "1.") + (i % 7 + 1) + ".0", i % 5 == 0 ? "msstore" : "winget" }).ToArray();
            var big = new Controller(new Winget(new FakeRunner().On("upgrade", 0, Demo.Table(true, rows)), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings { ShowDetails = false }, true);
            big.CheckNow();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) Changes.Sort(Changes.Filter(big.Updatable, "app 1"), "change");
            Ok(big.Updatable.Count == 600 && sw.ElapsedMilliseconds < 2000, "600 updates: search + sort 20 times in " + sw.ElapsedMilliseconds + " ms");
            var bw = new MainWindow(big); big.Win = bw;
            sw.Restart(); bw.Go("updates"); bw.Query = "demo app 5"; bw.Rebuild();
            var bt = Texts(bw); Ok(sw.ElapsedMilliseconds < 8000 && bt.Contains("APPS  ·  " + Changes.Filter(big.Updatable, "demo app 5").Count + " OF 600"), "600 updates: the page and a search build in " + sw.ElapsedMilliseconds + " ms");
            bw.ClosingForQuit = true; bw.Close();
        }
        class FakeSource : System.Windows.PresentationSource
        {
            System.Windows.Media.Visual root;
            public override System.Windows.Media.Visual RootVisual { get { return root; } set { root = value; } }
            protected override System.Windows.Media.CompositionTarget GetCompositionTargetCore() { return null; }
            public override bool IsDisposed { get { return false; } }
        }
    }
}
